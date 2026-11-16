using Rently.Data;
using Rently.Security;

namespace Rently.Services;

public interface IAuditService
{
    /// <summary>Writes an append-only audit entry. Actor is taken from the current request unless given.</summary>
    Task LogAsync(string action, string module, string? recordRef = null, string? oldValue = null, string? newValue = null, string outcome = "Success", DbTx? tx = null);
    Task LogSystemAsync(string action, string module, string? recordRef = null, string? oldValue = null, string? newValue = null, DbTx? tx = null);
    Task SecurityEventAsync(string type, string? subject, string? details = null);
}

public sealed class AuditService : IAuditService
{
    private readonly IDb _db;
    private readonly IHttpContextAccessor _http;
    private readonly ILogger<AuditService> _log;
    public AuditService(IDb db, IHttpContextAccessor http, ILogger<AuditService> log) { _db = db; _http = http; _log = log; }

    public Task LogAsync(string action, string module, string? recordRef = null, string? oldValue = null, string? newValue = null, string outcome = "Success", DbTx? tx = null)
    {
        var ctx = _http.HttpContext;
        var u = ctx?.User;
        string type = "System", name = "System";
        int? id = null;
        if (u?.IsStaff() == true) { type = "Admin"; id = u.StaffId(); name = u.DisplayName(); }
        else if (u?.IsUser() == true) { type = "User"; id = u.UserId(); name = u.DisplayName(); }
        return Write(type, id, name, action, module, recordRef, oldValue, newValue, outcome, tx);
    }

    public Task LogSystemAsync(string action, string module, string? recordRef = null, string? oldValue = null, string? newValue = null, DbTx? tx = null)
        => Write("System", null, "System", action, module, recordRef, oldValue, newValue, "Success", tx);

    private async Task Write(string type, int? id, string name, string action, string module, string? recordRef, string? oldValue, string? newValue, string outcome, DbTx? tx)
    {
        var ctx = _http.HttpContext;
        await _db.ExecuteAsync(@"INSERT INTO dbo.AuditLogs (ActorType, ActorId, ActorName, Action, Module, RecordRef, OldValue, NewValue, Outcome, Ip, UserAgent)
                                 VALUES (@type, @id, @name, @action, @module, @rec, @old, @new, @outcome, @ip, @ua)",
            new
            {
                type, id, name = Cut(name, 120), action = Cut(action, 150), module, rec = Cut(recordRef, 60), old = Cut(oldValue, 1000), @new = Cut(newValue, 1000), outcome,
                ip = ctx?.Connection.RemoteIpAddress?.ToString(), ua = Cut(ctx?.Request.Headers.UserAgent.ToString(), 300)
            }, tx);
    }

    public async Task SecurityEventAsync(string type, string? subject, string? details = null)
    {
        var ctx = _http.HttpContext;
        try
        {
            await _db.ExecuteAsync("INSERT INTO dbo.SecurityEvents (EventType, Subject, Ip, Path, Details) VALUES (@type, @s, @ip, @path, @d)",
                new { type, s = Cut(subject, 256), ip = ctx?.Connection.RemoteIpAddress?.ToString(), path = Cut(ctx?.Request.Path.Value, 300), d = Cut(details, 1000) });
        }
        catch (DatabaseUnavailableException ex) { _log.LogWarning(ex, "Security event not stored: {Type}", type); }
    }

    private static string? Cut(string? s, int max) => s is null ? null : s.Length > max ? s[..max] : s;
}
