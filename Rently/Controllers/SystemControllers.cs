using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Rently.Data;
using Rently.Security;
using Rently.Services;

namespace Rently.Controllers;

[AllowAnonymous]
[Route("error")]
public sealed class ErrorController : Controller
{
    private readonly ILogger<ErrorController> _log;
    public ErrorController(ILogger<ErrorController> log) { _log = log; }

    [Route("{code:int}")]
    [IgnoreAntiforgeryToken]
    public IActionResult Code(int code)
    {
        if (code == 500)
        {
            var ex = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
            if (ex?.Error is DatabaseUnavailableException) { Response.StatusCode = 503; return View("Database"); }
            if (ex?.Error is Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException) { Response.StatusCode = 400; return View("SessionExpired"); }
            if (ex is not null) _log.LogError(ex.Error, "Unhandled error on {Path}", ex.Path);
        }
        Response.StatusCode = code is >= 400 and < 600 ? code : 500;
        ViewData["Code"] = code;
        return code switch
        {
            400 => View("SessionExpired"),
            401 => View("SessionExpired"),
            403 => View("AccessDenied"),
            404 => View("NotFound"),
            405 => View("Generic", ("Method not allowed", "That action isn't available this way. Go back and use the buttons on the page.")),
            429 => View("Generic", ("Too many requests", "You're going a bit fast. Wait a minute and try again.")),
            503 => View("Generic", ("Temporarily unavailable", "We're having trouble right now. Please try again shortly.")),
            _ => View("ServerError"),
        };
    }

    [Route("database")]
    public IActionResult Database() { Response.StatusCode = 503; return View("Database"); }

    [Route("maintenance")]
    public IActionResult Maintenance([FromServices] ISettingsService s) { Response.StatusCode = 503; return View("Maintenance", s.Get(SettingKeys.MaintenanceMessage)); }
}

/// <summary>
/// Serves uploaded files. Public images (listings, categories, banners, profile photos) are served to anyone;
/// private files (ID documents, claim evidence, condition photos, support attachments) only to their owner,
/// the other party of the related booking, or staff with the right permission. Every private access is audited.
/// </summary>
[Route("files")]
public sealed class FilesController : Controller
{
    private readonly IFileStorage _files;
    private readonly IDb _db;
    private readonly IPermissionService _perm;
    private readonly IAuditService _audit;
    public FilesController(IFileStorage files, IDb db, IPermissionService perm, IAuditService audit) { _files = files; _db = db; _perm = perm; _audit = audit; }

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> Get(Guid id, [FromQuery] int? w)
    {
        var f = await _files.OpenAsync(id);
        if (f is null) return NotFound();
        var (stream, type, name, meta) = f.Value;
        if (meta.Bool("IsPrivate"))
        {
            // Staff cookies are scoped to /admin, so staff open private files through /admin/files/{id}.
            var allowed = await CanUserSeeAsync(id, meta);
            if (!allowed) { await stream.DisposeAsync(); return NotFound(); }
            await _audit.LogAsync("Viewed private file", "Files", id.ToString()[..8], null, meta.Str("Purpose"));
            Response.Headers.CacheControl = "private, no-store";
        }
        else
        {
            // A file id never points to different content (a new upload gets a new id), so public images can be cached for long.
            // ?w= asks for a smaller copy: two sizes only (cards/thumbnails and the item gallery), so few files are generated.
            var size = w is null or <= 0 ? 0 : w <= 480 ? 480 : 1200;
            var etag = "\"" + id.ToString("N") + (size > 0 ? "-" + size : "") + "\"";
            Response.Headers.CacheControl = "public, max-age=2592000, immutable";
            Response.Headers.ETag = etag;
            if (Request.Headers.IfNoneMatch.ToString().Contains(etag, StringComparison.Ordinal)) { await stream.DisposeAsync(); return StatusCode(304); }
            if (size > 0 && await _files.OpenResizedAsync(id, size) is { } small)
            {
                await stream.DisposeAsync();
                Response.Headers["X-Content-Type-Options"] = "nosniff";
                return File(small, "image/jpeg");
            }
        }
        Response.Headers["Content-Disposition"] = (type == "application/pdf" ? "attachment" : "inline") + "; filename=\"" + Uri.EscapeDataString(name) + "\"";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(stream, type);
    }

    private async Task<bool> CanUserSeeAsync(Guid id, Row meta)
    {
        if (!User.IsUser()) return false;
        var uid = User.UserId();
        if (meta.IntOrNull("OwnerUserId") == uid) return true;
        // Evidence and condition photos are visible to both parties of the booking.
        var n = await _db.ScalarAsync<int>(@"SELECT COUNT(1) FROM dbo.DisputeEvidence e JOIN dbo.Disputes d ON d.DisputeId = e.DisputeId JOIN dbo.Bookings b ON b.BookingId = d.BookingId
                                             WHERE e.FileId = @id AND (b.RenterUserId = @uid OR b.OwnerUserId = @uid)", new { id, uid });
        if (n > 0) return true;
        n = await _db.ScalarAsync<int>(@"SELECT COUNT(1) FROM dbo.ConditionReportPhotos p JOIN dbo.BookingConditionReports r ON r.ReportId = p.ReportId JOIN dbo.Bookings b ON b.BookingId = r.BookingId
                                         WHERE p.FileId = @id AND (b.RenterUserId = @uid OR b.OwnerUserId = @uid)", new { id, uid });
        return n > 0;
    }
}

/// <summary>Staff access to any stored file (cookie path /admin), permission-checked by purpose and audited.</summary>
[Area("Admin")]
[Route("admin/files")]
[Authorize(Policy = AuthConstants.StaffPolicy)]
public sealed class AdminFilesController : Controller
{
    private readonly IFileStorage _files;
    private readonly IPermissionService _perm;
    private readonly IAuditService _audit;
    public AdminFilesController(IFileStorage files, IPermissionService perm, IAuditService audit) { _files = files; _perm = perm; _audit = audit; }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var f = await _files.OpenAsync(id);
        if (f is null) return NotFound();
        var (stream, type, name, meta) = f.Value;
        var needed = meta.Str("Purpose") switch
        {
            "document" => "Users.View",
            "evidence" => "Disputes.View",
            "condition" => "Bookings.View",
            "case" => "Operations.View",
            _ => null
        };
        if (needed is not null && !await _perm.HasAsync(User, needed)) { await stream.DisposeAsync(); return Forbid(); }
        if (meta.Bool("IsPrivate")) await _audit.LogAsync("Viewed private file", "Files", id.ToString()[..8], null, meta.Str("Purpose") + " " + name);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["Content-Disposition"] = (type == "application/pdf" ? "attachment" : "inline") + "; filename=\"" + Uri.EscapeDataString(name) + "\"";
        return File(stream, type);
    }
}
