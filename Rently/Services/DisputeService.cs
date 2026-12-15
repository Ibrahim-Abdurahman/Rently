using Rently.Data;
using Rently.Infrastructure;

namespace Rently.Services;

public interface IDisputeService
{
    Task<int> OpenAsync(int bookingId, string party, int userId, string userName, string disputeType, decimal claimAmount, string description, IFormFileCollection? files);
    Task AddEvidenceAsync(int disputeId, Actor actor, string party, int? userId, string? note, IFormFileCollection? files);
    Task ResolveAsync(int disputeId, string decision, decimal deduct, decimal refundRenter, string reason, Actor staff);
    Task SetUnderReviewAsync(int disputeId, Actor staff);
}

public sealed class DisputeService : IDisputeService
{
    public static readonly string[] Types = { "Damage", "Missing item or accessory", "Late return", "Item not as described", "Item not handed over", "Cleaning", "Other" };
    public static readonly string[] Decisions = { "Deduct from deposit", "Release deposit in full", "Refund renter", "Deduct and refund" };

    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IAuditService _audit;
    private readonly INotificationService _notify;
    private readonly IFinanceService _finance;
    private readonly IFileStorage _files;
    private readonly Fmt _fmt;

    public DisputeService(IDb db, ISettingsService s, IAuditService audit, INotificationService notify, IFinanceService finance, IFileStorage files, Fmt fmt)
    { _db = db; _s = s; _audit = audit; _notify = notify; _finance = finance; _files = files; _fmt = fmt; }

    public async Task<int> OpenAsync(int bookingId, string party, int userId, string userName, string disputeType, decimal claimAmount, string description, IFormFileCollection? files)
    {
        if (!Types.Contains(disputeType)) throw new BusinessException("Choose what the issue is about.");
        description = Validation.Clean(description, 2000);
        if (description.Length < 20) throw new BusinessException("Describe the issue in at least 20 characters.");
        if (claimAmount < 0) throw new BusinessException("The claim amount can't be negative.");
        var b = await _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName, d.Amount AS DepositHeld, d.DeductedAmount, d.ReleasedAmount, d.Status AS DepositStatus
                                             FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId LEFT JOIN dbo.SecurityDeposits d ON d.BookingId = b.BookingId
                                             WHERE b.BookingId = @bookingId", new { bookingId }) ?? throw new BusinessException("Booking not found.");
        var isOwner = party == "Owner" && b.IntOrNull("OwnerUserId") == userId;
        var isRenter = party == "Renter" && b.Int("RenterUserId") == userId;
        if (!isOwner && !isRenter) throw new BusinessException("Booking not found.");
        var status = b.Str("Status");
        var claimHours = _s.GetInt(SettingKeys.DepositClaimWindowHours, 48);
        var inWindow = status is BookingStatus.Returned or BookingStatus.ActiveRental or BookingStatus.Overdue or BookingStatus.ReturnDue or BookingStatus.ExtensionRequested
                       || (status == BookingStatus.Completed && b.DateOrNull("ReturnedUtc") is { } r && r.AddHours(claimHours) > DateTime.UtcNow);
        if (!inWindow) throw new BusinessException("Claims can be opened during the rental or within the claim window after return.");
        // Quick check for a friendly message; the authoritative check is repeated under a lock inside the transaction below.
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Disputes WHERE BookingId = @bookingId AND Status IN (N'Open', N'Under Review')", new { bookingId }) > 0)
            throw new BusinessException("There is already an open claim for this booking.");
        if (isOwner)
        {
            var remaining = b.Dec("DepositHeld") - b.Dec("DeductedAmount") - b.Dec("ReleasedAmount");
            if (claimAmount > remaining && remaining > 0) throw new BusinessException($"Claims are settled from the deposit (up to {_fmt.Money(remaining)}). Contact Rently for larger losses.");
        }
        var against = isOwner ? b.Int("RenterUserId") : b.IntOrNull("OwnerUserId");
        var id = await _db.InTransactionAsync(async tx =>
        {
            // Serialise claim creation per booking so two simultaneous submissions can't both open a claim.
            var lockResult = await _db.ScalarAsync<int>("DECLARE @r int; EXEC @r = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000; SELECT @r;",
                new { res = "dispute:booking:" + bookingId }, tx);
            if (lockResult < 0) throw new BusinessException("Another claim is being submitted for this booking. Try again in a moment.");
            if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Disputes WHERE BookingId = @bookingId AND Status IN (N'Open', N'Under Review')", new { bookingId }, tx) > 0)
                throw new BusinessException("There is already an open claim for this booking.");
            var did = await _db.ScalarAsync<int>(@"INSERT INTO dbo.Disputes (BookingId, RaisedByType, RaisedById, AgainstUserId, DisputeType, ClaimAmount, Description, Status, DecisionDueUtc)
                                                  OUTPUT INSERTED.DisputeId VALUES (@bookingId, @party, @userId, @against, @disputeType, @claimAmount, @description, N'Open', DATEADD(DAY, @days, SYSUTCDATETIME()))",
                new { bookingId, party, userId, against, disputeType, claimAmount, description, days = _s.GetInt(SettingKeys.DisputeDecisionDays, 3) }, tx);
            await _db.ExecuteAsync("UPDATE dbo.SecurityDeposits SET Status = N'Disputed' WHERE BookingId = @bookingId AND Status IN (N'Held', N'Refundable')", new { bookingId }, tx);
            if (BookingStatus.CanMove(status, BookingStatus.Disputed))
            {
                await _db.ExecuteAsync("UPDATE dbo.Bookings SET Status = N'Disputed', UpdatedUtc = SYSUTCDATETIME() WHERE BookingId = @bookingId", new { bookingId }, tx);
                await _db.ExecuteAsync("INSERT INTO dbo.BookingStatusHistory (BookingId, FromStatus, ToStatus, ActorType, ActorId, ActorName, Reason) VALUES (@bookingId, @status, N'Disputed', N'User', @userId, @name, @reason)",
                    new { bookingId, status, userId, name = userName, reason = "Claim DS-" + did + ": " + disputeType }, tx);
            }
            await _db.ExecuteAsync("UPDATE dbo.MemberEarnings SET Status = N'On hold', UpdatedUtc = SYSUTCDATETIME() WHERE BookingId = @bookingId AND Status IN (N'Pending', N'Available')", new { bookingId }, tx);
            if (files is not null)
                foreach (var f in files.Where(f => f.Length > 0).Take(10)) // browsers send an empty part when no file is chosen
                {
                    var sf = await _files.SaveAsync(f, "evidence", true, userId, null, allowPdf: true, tx);
                    await _db.ExecuteAsync("INSERT INTO dbo.DisputeEvidence (DisputeId, FileId, ByType, ById, ByName) VALUES (@did, @fid, @party, @userId, @name)", new { did, fid = sf.FileId, party, userId, name = userName }, tx);
                }
            await _audit.LogAsync("Opened claim", "Disputes", "DS-" + did, null, $"{disputeType} – {_fmt.Money(claimAmount)} on {b.Str("BookingRef")}", tx: tx);
            var data = new Dictionary<string, string?> { ["booking_ref"] = b.Str("BookingRef"), ["dispute_ref"] = "DS-" + did, ["type"] = disputeType, ["item"] = b.Str("ListingName") };
            await _notify.NotifyAdminsAsync("dispute.opened", data, $"/admin/disputes/{did}", tx);
            if (against is { } ag) await _notify.NotifyUserAsync(ag, "dispute.opened_against", isOwner ? "Customer" : "Member", data, isOwner ? $"/customer/bookings/{bookingId}" : $"/member/bookings/{bookingId}", tx);
            return did;
        });
        return id;
    }

    public async Task AddEvidenceAsync(int disputeId, Actor actor, string party, int? userId, string? note, IFormFileCollection? files)
    {
        var d = await _db.QuerySingleAsync("SELECT d.*, b.RenterUserId, b.OwnerUserId FROM dbo.Disputes d JOIN dbo.Bookings b ON b.BookingId = d.BookingId WHERE d.DisputeId = @disputeId", new { disputeId })
                ?? throw new BusinessException("Claim not found.");
        if (userId is { } u && d.Int("RenterUserId") != u && d.IntOrNull("OwnerUserId") != u) throw new BusinessException("Claim not found.");
        if (d.Str("Status") is "Resolved" or "Rejected") throw new BusinessException("This claim is closed.");
        note = Validation.Clean(note, 2000);
        var realFiles = files?.Where(f => f.Length > 0).Take(10).ToList() ?? new List<IFormFile>(); // browsers send an empty part when no file is chosen
        if (note.Length == 0 && realFiles.Count == 0) throw new BusinessException("Add a note or a file.");
        await _db.InTransactionAsync(async tx =>
        {
            if (note.Length > 0)
                await _db.ExecuteAsync("INSERT INTO dbo.DisputeEvidence (DisputeId, Note, ByType, ById, ByName) VALUES (@disputeId, @note, @party, @id, @name)", new { disputeId, note, party, id = actor.Id, name = actor.Name }, tx);
            foreach (var f in realFiles)
                {
                    var sf = await _files.SaveAsync(f, "evidence", true, userId, actor.Type == "Admin" ? actor.Id : null, allowPdf: true, tx);
                    await _db.ExecuteAsync("INSERT INTO dbo.DisputeEvidence (DisputeId, FileId, ByType, ById, ByName) VALUES (@disputeId, @fid, @party, @id, @name)", new { disputeId, fid = sf.FileId, party, id = actor.Id, name = actor.Name }, tx);
                }
            await _audit.LogAsync("Added claim evidence", "Disputes", "DS-" + disputeId, tx: tx);
        });
    }

    public async Task SetUnderReviewAsync(int disputeId, Actor staff)
    {
        var n = await _db.ExecuteAsync("UPDATE dbo.Disputes SET Status = N'Under Review' WHERE DisputeId = @disputeId AND Status = N'Open'", new { disputeId });
        if (n == 1) await _audit.LogAsync("Started reviewing claim", "Disputes", "DS-" + disputeId, "Open", "Under Review");
    }

    public async Task ResolveAsync(int disputeId, string decision, decimal deduct, decimal refundRenter, string reason, Actor staff)
    {
        if (!Decisions.Contains(decision)) throw new BusinessException("Choose a decision.");
        reason = Validation.Clean(reason, 2000);
        if (reason.Length < 20) throw new BusinessException("Explain the decision in at least 20 characters. It is shared with both parties.");
        var d = await _db.QuerySingleAsync(@"SELECT d.*, b.BookingRef, b.RenterUserId, b.OwnerUserId, b.Status AS BookingStatus FROM dbo.Disputes d JOIN dbo.Bookings b ON b.BookingId = d.BookingId WHERE d.DisputeId = @disputeId", new { disputeId })
                ?? throw new BusinessException("Claim not found.");
        if (d.Str("Status") is "Resolved" or "Rejected") throw new BusinessException("This claim is already closed.");
        if (decision == "Release deposit in full") deduct = 0;
        if (decision is "Release deposit in full" or "Deduct from deposit") refundRenter = 0;
        if (decision == "Refund renter") deduct = 0;
        if (deduct < 0 || refundRenter < 0) throw new BusinessException("Amounts can't be negative.");
        var bookingId = d.Int("BookingId");
        var hasDeposit = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.SecurityDeposits WHERE BookingId = @bookingId AND Status = N'Disputed'", new { bookingId }) > 0;
        // Validate everything before writing anything, so a failure can never leave a refund behind with the claim still open.
        if (!hasDeposit && deduct > 0) throw new BusinessException("There is no held deposit to deduct from.");
        var final = decision == "Release deposit in full" && d.Dec("ClaimAmount") > 0 ? "Rejected" : "Resolved";
        await _db.InTransactionAsync(async tx =>
        {
            // Close the claim first, guarded on its status: a second click or a concurrent resolve finds it closed and stops here.
            var closed = await _db.ExecuteAsync("UPDATE dbo.Disputes SET Status = @final, ClosedUtc = SYSUTCDATETIME() WHERE DisputeId = @disputeId AND Status NOT IN (N'Resolved', N'Rejected')", new { disputeId, final }, tx);
            if (closed == 0) throw new BusinessException("This claim is already closed.");
            if (hasDeposit)
            {
                await _db.ExecuteAsync("UPDATE dbo.SecurityDeposits SET Status = N'Refundable' WHERE BookingId = @bookingId AND Status = N'Disputed'", new { bookingId }, tx);
                await _finance.ReleaseDepositAsync(bookingId, deduct, $"Claim DS-{disputeId}: {d.Str("DisputeType")}", staff, disputeId, tx);
            }
            await _db.ExecuteAsync(@"INSERT INTO dbo.DisputeResolutions (DisputeId, Decision, DeductAmount, ReleaseAmount, Reason, StaffId) VALUES (@disputeId, @decision, @deduct, 0, @reason, @sid)",
                new { disputeId, decision, deduct, reason, sid = staff.Id }, tx);
            await _db.ExecuteAsync("UPDATE dbo.MemberEarnings SET Status = N'Pending', UpdatedUtc = SYSUTCDATETIME() WHERE BookingId = @bookingId AND Status = N'On hold'", new { bookingId }, tx);
            if (d.Str("BookingStatus") == BookingStatus.Disputed)
            {
                var to = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Bookings WHERE BookingId = @bookingId AND ReturnedUtc IS NOT NULL", new { bookingId }, tx) > 0 ? BookingStatus.Returned : BookingStatus.Completed;
                await _db.ExecuteAsync("UPDATE dbo.Bookings SET Status = @to, UpdatedUtc = SYSUTCDATETIME() WHERE BookingId = @bookingId", new { bookingId, to }, tx);
                await _db.ExecuteAsync("INSERT INTO dbo.BookingStatusHistory (BookingId, FromStatus, ToStatus, ActorType, ActorId, ActorName, Reason) VALUES (@bookingId, N'Disputed', @to, N'Admin', @sid, @name, @r)",
                    new { bookingId, to, sid = staff.Id, name = staff.Name, r = "Claim DS-" + disputeId + " " + final.ToLowerInvariant() }, tx);
            }
            await _audit.LogAsync("Resolved claim", "Disputes", "DS-" + disputeId, d.Str("Status"), $"{decision}: deduct {_fmt.Money(deduct)}, refund {_fmt.Money(refundRenter)}", tx: tx);
            var data = new Dictionary<string, string?> { ["dispute_ref"] = "DS-" + disputeId, ["booking_ref"] = d.Str("BookingRef"), ["decision"] = decision, ["reason"] = reason };
            await _notify.NotifyUserAsync(d.Int("RenterUserId"), "dispute.resolved", "Customer", data, $"/customer/bookings/{bookingId}", tx);
            if (d.IntOrNull("OwnerUserId") is { } o) await _notify.NotifyUserAsync(o, "dispute.resolved", "Member", data, $"/member/bookings/{bookingId}", tx);
        });
        // The renter refund is created only once the claim is closed. Because the claim can no longer be resolved again, a retry can't refund twice.
        if (refundRenter > 0)
        {
            try { await _finance.RequestManualRefundAsync(bookingId, refundRenter, $"Claim DS-{disputeId}: {reason}", staff); }
            catch (BusinessException ex) { throw new BusinessException($"The claim was resolved, but the renter refund wasn't created: {ex.Message} Issue it from Refunds."); }
        }
    }
}
