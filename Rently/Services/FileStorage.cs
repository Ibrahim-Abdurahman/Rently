using System.Security.Cryptography;
using System.Text;
using Rently.Data;
using Rently.Infrastructure;

namespace Rently.Services;

public sealed record StoredFile(Guid FileId, string ContentType, string OriginalName, long Size);

public interface IFileStorage
{
    /// <summary>Validates and stores an upload. Purpose: listing, profile, document, evidence, condition, category, banner, case.</summary>
    Task<StoredFile> SaveAsync(IFormFile file, string purpose, bool isPrivate, int? ownerUserId, int? ownerStaffId, bool allowPdf = false, DbTx? tx = null);
    Task<(Stream Stream, string ContentType, string Name, Row Meta)?> OpenAsync(Guid fileId);
    /// <summary>A smaller JPEG copy of a public photo (made once, then reused), or null to serve the original.</summary>
    Task<Stream?> OpenResizedAsync(Guid fileId, int width);
    Task DeleteAsync(Guid fileId);
}

/// <summary>
/// Files live under App_Data/uploads (outside wwwroot, never executable). Names are random GUIDs; the original
/// name is only stored as metadata. Content is accepted only when the magic bytes match JPEG, PNG, WEBP or PDF.
/// </summary>
public sealed class FileStorage : IFileStorage
{
    private readonly IDb _db;
    private readonly ISettingsService _settings;
    private readonly string _root;

    public FileStorage(IDb db, ISettingsService settings, IWebHostEnvironment env, IConfiguration cfg)
    {
        _db = db; _settings = settings;
        var configured = cfg["Rently:UploadsPath"];
        _root = string.IsNullOrWhiteSpace(configured) ? Path.Combine(env.ContentRootPath, "App_Data", "uploads") : configured;
        Directory.CreateDirectory(_root);
    }

    public static string? DetectType(ReadOnlySpan<byte> h)
    {
        if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return "image/jpeg";
        if (h.Length >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47 && h[4] == 0x0D && h[5] == 0x0A && h[6] == 0x1A && h[7] == 0x0A) return "image/png";
        if (h.Length >= 12 && h[0] == (byte)'R' && h[1] == (byte)'I' && h[2] == (byte)'F' && h[3] == (byte)'F' && h[8] == (byte)'W' && h[9] == (byte)'E' && h[10] == (byte)'B' && h[11] == (byte)'P') return "image/webp";
        if (h.Length >= 5 && h[0] == (byte)'%' && h[1] == (byte)'P' && h[2] == (byte)'D' && h[3] == (byte)'F' && h[4] == (byte)'-') return "application/pdf";
        return null;
    }

    /// <summary>Rejects polyglot files: image or PDF bytes that also carry HTML or script markers.</summary>
    public static bool HasScriptMarkers(byte[] data, string contentType)
    {
        var sample = Encoding.ASCII.GetString(data, 0, Math.Min(data.Length, 1024 * 1024)).ToLowerInvariant();
        if (sample.Contains("<script", StringComparison.Ordinal) || sample.Contains("<?php", StringComparison.Ordinal) || sample.Contains("<html", StringComparison.Ordinal) || sample.Contains("<svg", StringComparison.Ordinal)) return true;
        if (contentType == "application/pdf" && (sample.Contains("/javascript", StringComparison.Ordinal) || sample.Contains("/js ", StringComparison.Ordinal) || sample.Contains("/launch", StringComparison.Ordinal) || sample.Contains("/embeddedfile", StringComparison.Ordinal))) return true;
        return false;
    }

    public async Task<StoredFile> SaveAsync(IFormFile file, string purpose, bool isPrivate, int? ownerUserId, int? ownerStaffId, bool allowPdf = false, DbTx? tx = null)
    {
        var maxBytes = _settings.GetInt(SettingKeys.UploadMaxMb, 8) * 1024L * 1024L;
        if (file.Length == 0) throw new BusinessException("The file is empty.");
        if (file.Length > maxBytes) throw new BusinessException($"Files must be {maxBytes / 1024 / 1024} MB or smaller.");
        byte[] data;
        await using (var s = file.OpenReadStream())
        using (var ms = new MemoryStream())
        {
            await s.CopyToAsync(ms);
            data = ms.ToArray();
        }
        var type = DetectType(data);
        if (type is null || (type == "application/pdf" && !allowPdf))
            throw new BusinessException(allowPdf ? "Upload a JPG, PNG, WEBP or PDF file." : "Upload a JPG, PNG or WEBP image.");
        if (HasScriptMarkers(data, type)) throw new BusinessException("This file can't be accepted. Save it again as a plain image or PDF and retry.");

        var id = Guid.NewGuid();
        var ext = type switch { "image/jpeg" => ".jpg", "image/png" => ".png", "image/webp" => ".webp", _ => ".pdf" };
        var folder = Path.Combine(_root, purpose, DateTime.UtcNow.ToString("yyyyMM"));
        Directory.CreateDirectory(folder);
        var rel = Path.Combine(purpose, DateTime.UtcNow.ToString("yyyyMM"), id.ToString("N") + ext + ".bin");
        await File.WriteAllBytesAsync(Path.Combine(_root, rel), data);
        var name = Path.GetFileName(file.FileName);
        if (name.Length > 200) name = name[..200];
        var (w, h) = ImageSize(data, type);
        await _db.ExecuteAsync(@"INSERT INTO dbo.StoredFiles (FileId, Purpose, OwnerUserId, OwnerStaffId, OriginalName, ContentType, SizeBytes, StoragePath, Sha256, IsPrivate, Width, Height)
                                 VALUES (@id, @purpose, @u, @st, @name, @type, @size, @path, @sha, @priv, @w, @h)",
            new { id, purpose, u = ownerUserId, st = ownerStaffId, name, type, size = (long)data.Length, path = rel, sha = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(), priv = isPrivate, w, h }, tx);
        return new StoredFile(id, type, name, data.Length);
    }

    private static (int?, int?) ImageSize(byte[] d, string type)
    {
        try
        {
            if (type == "image/png" && d.Length > 24) return ((d[16] << 24) | (d[17] << 16) | (d[18] << 8) | d[19], (d[20] << 24) | (d[21] << 16) | (d[22] << 8) | d[23]);
            if (type == "image/jpeg")
            {
                var i = 2;
                while (i + 9 < d.Length)
                {
                    if (d[i] != 0xFF) { i++; continue; }
                    var marker = d[i + 1];
                    var len = (d[i + 2] << 8) | d[i + 3];
                    if (marker is >= 0xC0 and <= 0xC3) return ((d[i + 7] << 8) | d[i + 8], (d[i + 5] << 8) | d[i + 6]);
                    i += 2 + len;
                }
            }
        }
        catch (IndexOutOfRangeException) { }
        return (null, null);
    }

    public async Task<(Stream Stream, string ContentType, string Name, Row Meta)?> OpenAsync(Guid fileId)
    {
        var row = await _db.QuerySingleAsync("SELECT * FROM dbo.StoredFiles WHERE FileId = @fileId AND IsDeleted = 0", new { fileId });
        if (row is null) return null;
        var full = Path.GetFullPath(Path.Combine(_root, row.Str("StoragePath")));
        if (!full.StartsWith(Path.GetFullPath(_root), StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) return null;
        return (File.OpenRead(full), row.Str("ContentType"), row.Str("OriginalName"), row);
    }

    private static readonly SemaphoreSlim ResizeGate = new(2, 2);

    public async Task<Stream?> OpenResizedAsync(Guid fileId, int width)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var row = await _db.QuerySingleAsync("SELECT StoragePath, ContentType, IsPrivate FROM dbo.StoredFiles WHERE FileId = @fileId AND IsDeleted = 0", new { fileId });
        if (row is null || row.Bool("IsPrivate") || row.Str("ContentType") is not ("image/jpeg" or "image/png")) return null;
        var root = Path.GetFullPath(_root);
        var src = Path.GetFullPath(Path.Combine(_root, row.Str("StoragePath")));
        if (!src.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(src)) return null;
        var dir = Path.Combine(root, "_resized");
        var dest = Path.Combine(dir, $"{fileId:N}-{width}.jpg");
        if (!File.Exists(dest))
        {
            await ResizeGate.WaitAsync();
            try
            {
                if (!File.Exists(dest))
                {
                    Directory.CreateDirectory(dir);
                    if (!ImageResizer.TryResize(src, dest, width)) return null;
                }
            }
            finally { ResizeGate.Release(); }
        }
        return File.OpenRead(dest);
    }

    public Task DeleteAsync(Guid fileId) => _db.ExecuteAsync("UPDATE dbo.StoredFiles SET IsDeleted = 1 WHERE FileId = @fileId", new { fileId });
}
