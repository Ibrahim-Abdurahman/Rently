using System.Text.RegularExpressions;
using Rently.Data;
using Rently.Infrastructure;

namespace Rently.Services;

public interface ICommunityService
{
    /// <summary>Finds or creates the conversation between a renter and the listing owner (optionally for a booking). Returns its id.</summary>
    Task<int> StartConversationAsync(int renterId, int listingId, int? bookingId);
    /// <summary>Conversation if the user is a participant (renter or owner), else null.</summary>
    Task<Row?> GetConversationForUserAsync(int conversationId, int userId);
    Task<List<Row>> MessagesAsync(int conversationId, int? markReadForUserId);
    Task SendMessageAsync(int conversationId, int userId, string userName, string body);
    Task ReportMessageAsync(long messageId, int userId, string reason);
    Task<int> CreateReviewAsync(int bookingId, int authorId, string direction, int itemRating, int? serviceRating, string headline, string body);
    Task RespondToReviewAsync(int reviewId, int userId, string body);
    Task RecalculateRatingsAsync(int listingId, int? ownerUserId);
    Task MarkNotificationsReadAsync(int? userId, int? staffId, long? notificationId);
}

public sealed partial class CommunityService : ICommunityService
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly INotificationService _notify;
    private readonly IAuditService _audit;
    public CommunityService(IDb db, ISettingsService s, INotificationService notify, IAuditService audit) { _db = db; _s = s; _notify = notify; _audit = audit; }

    [GeneratedRegex(@"(\+?\d[\d\s\-]{7,}\d)|([A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,})")]
    private static partial Regex ContactRx();

    /// <summary>Hides phone numbers and email addresses (used before a booking is confirmed).</summary>
    public static string MaskContacts(string body) => ContactRx().Replace(body, "[contact details hidden until booking is confirmed]");

    public async Task<int> StartConversationAsync(int renterId, int listingId, int? bookingId)
    {
        var l = await _db.QuerySingleAsync("SELECT OwnerType, OwnerUserId FROM dbo.Listings WHERE ListingId = @listingId AND IsDeleted = 0", new { listingId }) ?? throw new BusinessException("Listing not found.");
        if (l.IntOrNull("OwnerUserId") == renterId) throw new BusinessException("You can't message yourself.");
        if (bookingId is { } b && await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Bookings WHERE BookingId = @b AND RenterUserId = @renterId AND ListingId = @listingId", new { b, renterId, listingId }) == 0)
            throw new BusinessException("Booking not found.");
        var existing = await _db.ScalarAsync<int?>(@"SELECT TOP 1 ConversationId FROM dbo.Conversations WHERE RenterUserId = @renterId AND ListingId = @listingId
                                                     AND ((@bookingId IS NULL AND BookingId IS NULL) OR BookingId = @bookingId) ORDER BY ConversationId DESC", new { renterId, listingId, bookingId });
        if (existing is { } id) return id;
        return await _db.ScalarAsync<int>(@"INSERT INTO dbo.Conversations (BookingId, ListingId, RenterUserId, OwnerUserId, IsRentlyOwner) OUTPUT INSERTED.ConversationId
                                            VALUES (@bookingId, @listingId, @renterId, @owner, @rently)", new { bookingId, listingId, renterId, owner = l.IntOrNull("OwnerUserId"), rently = l.Str("OwnerType") == "R" });
    }

    public Task<Row?> GetConversationForUserAsync(int conversationId, int userId) =>
        _db.QuerySingleAsync(@"SELECT c.*, l.Name AS ListingName, l.PublicRef, b.BookingRef, b.Status AS BookingStatus,
                               ru.FullName AS RenterName, ru.ProfileFileId AS RenterPhoto, COALESCE(mp.DisplayName, N'Rently') AS OwnerName, ou.ProfileFileId AS OwnerPhoto
                               FROM dbo.Conversations c JOIN dbo.Users ru ON ru.UserId = c.RenterUserId
                               LEFT JOIN dbo.Listings l ON l.ListingId = c.ListingId LEFT JOIN dbo.Bookings b ON b.BookingId = c.BookingId
                               LEFT JOIN dbo.Users ou ON ou.UserId = c.OwnerUserId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = c.OwnerUserId
                               WHERE c.ConversationId = @conversationId AND (c.RenterUserId = @userId OR c.OwnerUserId = @userId)", new { conversationId, userId });

    public async Task<List<Row>> MessagesAsync(int conversationId, int? markReadForUserId)
    {
        if (markReadForUserId is { } uid)
            await _db.ExecuteAsync("UPDATE dbo.Messages SET ReadUtc = SYSUTCDATETIME() WHERE ConversationId = @conversationId AND ReadUtc IS NULL AND (SenderUserId IS NULL OR SenderUserId <> @uid)", new { conversationId, uid });
        return await _db.QueryAsync(@"SELECT m.MessageId, m.SenderUserId, m.SenderStaffId, m.Body, m.IsSystem, m.IsRemoved, m.IsReported, m.CreatedUtc, m.ReadUtc,
                                      COALESCE(mp.DisplayName, u.FullName, s.FullName, N'Rently') AS SenderName
                                      FROM dbo.Messages m LEFT JOIN dbo.Users u ON u.UserId = m.SenderUserId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = m.SenderUserId
                                      LEFT JOIN dbo.StaffAccounts s ON s.StaffId = m.SenderStaffId
                                      WHERE m.ConversationId = @conversationId ORDER BY m.MessageId", new { conversationId });
    }

    public async Task SendMessageAsync(int conversationId, int userId, string userName, string body)
    {
        body = Validation.Clean(body, 2000);
        if (body.Length == 0) throw new BusinessException("Write a message.");
        var c = await GetConversationForUserAsync(conversationId, userId) ?? throw new BusinessException("Conversation not found.");
        if (c.Str("Status") == "Closed") throw new BusinessException("This conversation has been closed by Rently.");
        var recent = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Messages WHERE SenderUserId = @userId AND CreatedUtc > DATEADD(MINUTE, -1, SYSUTCDATETIME())", new { userId });
        if (recent >= 10) throw new BusinessException("You're sending messages too quickly. Wait a minute.");
        var confirmed = c.Str("BookingStatus") is BookingStatus.Confirmed or BookingStatus.ReadyForPickup or BookingStatus.ActiveRental or BookingStatus.ReturnDue
            or BookingStatus.ExtensionRequested or BookingStatus.Overdue or BookingStatus.Returned or BookingStatus.Completed or BookingStatus.Disputed;
        if (_s.GetBool(SettingKeys.BlockContacts, true) && !confirmed) body = MaskContacts(body);
        await _db.ExecuteAsync("INSERT INTO dbo.Messages (ConversationId, SenderUserId, Body) VALUES (@conversationId, @userId, @body); UPDATE dbo.Conversations SET LastMessageUtc = SYSUTCDATETIME() WHERE ConversationId = @conversationId",
            new { conversationId, userId, body });
        var toRenter = c.IntOrNull("OwnerUserId") == userId;
        int? recipient = toRenter ? c.Int("RenterUserId") : c.IntOrNull("OwnerUserId");
        if (recipient is { } r)
            await _notify.NotifyUserAsync(r, "message.new", toRenter ? "Customer" : "Member",
                new Dictionary<string, string?> { ["from"] = userName, ["preview"] = body.Length > 80 ? body[..80] + "…" : body },
                toRenter ? $"/customer/messages/{conversationId}" : $"/member/messages/{conversationId}");
    }

    public async Task ReportMessageAsync(long messageId, int userId, string reason)
    {
        reason = Validation.Clean(reason, 300);
        if (reason.Length < 5) throw new BusinessException("Tell us briefly what's wrong.");
        var n = await _db.ExecuteAsync(@"UPDATE m SET IsReported = 1, ReportReason = @reason FROM dbo.Messages m JOIN dbo.Conversations c ON c.ConversationId = m.ConversationId
                                         WHERE m.MessageId = @messageId AND (c.RenterUserId = @userId OR c.OwnerUserId = @userId) AND (m.SenderUserId IS NULL OR m.SenderUserId <> @userId)", new { messageId, userId, reason });
        if (n == 0) throw new BusinessException("Message not found.");
        await _db.ExecuteAsync("UPDATE c SET Status = N'Reported' FROM dbo.Conversations c JOIN dbo.Messages m ON m.ConversationId = c.ConversationId WHERE m.MessageId = @messageId AND c.Status = N'Open'", new { messageId });
        await _audit.LogAsync("Reported a message", "Messages", "M-" + messageId, null, reason);
    }

    public async Task<int> CreateReviewAsync(int bookingId, int authorId, string direction, int itemRating, int? serviceRating, string headline, string body)
    {
        if (direction is not ("RenterToOwner" or "OwnerToRenter")) throw new BusinessException("Invalid review.");
        if (itemRating is < 1 or > 5 || serviceRating is < 1 or > 5) throw new BusinessException("Choose a rating from 1 to 5 stars.");
        headline = Validation.Clean(headline, 80); body = Validation.Clean(body, 2000);
        if (headline.Length < 3) throw new BusinessException("Add a short headline.");
        if (body.Length < 20) throw new BusinessException("Write at least 20 characters.");
        var b = await _db.QuerySingleAsync("SELECT BookingId, ListingId, RenterUserId, OwnerUserId, Status, BookingRef FROM dbo.Bookings WHERE BookingId = @bookingId", new { bookingId }) ?? throw new BusinessException("Booking not found.");
        if (b.Str("Status") is not (BookingStatus.Returned or BookingStatus.Completed)) throw new BusinessException("You can review after the item has been returned.");
        if (direction == "RenterToOwner" && b.Int("RenterUserId") != authorId) throw new BusinessException("Booking not found.");
        if (direction == "OwnerToRenter")
        {
            if (b.IntOrNull("OwnerUserId") != authorId) throw new BusinessException("Booking not found.");
            if (!_s.GetBool(SettingKeys.MemberOwnerReviews, true)) throw new BusinessException("Reviews of renters are turned off.");
        }
        int? subject = direction == "RenterToOwner" ? b.IntOrNull("OwnerUserId") : b.Int("RenterUserId");
        try
        {
            var id = await _db.ScalarAsync<int>(@"INSERT INTO dbo.Reviews (BookingId, ListingId, AuthorUserId, SubjectUserId, Direction, ItemRating, ServiceRating, Headline, Body, EditableUntilUtc)
                                                 OUTPUT INSERTED.ReviewId VALUES (@bookingId, @lid, @authorId, @subject, @direction, @itemRating, @serviceRating, @headline, @body, DATEADD(HOUR, 48, SYSUTCDATETIME()))",
                new { bookingId, lid = b.Int("ListingId"), authorId, subject, direction, itemRating, serviceRating, headline, body });
            await RecalculateRatingsAsync(b.Int("ListingId"), b.IntOrNull("OwnerUserId"));
            if (direction == "RenterToOwner" && subject is { } owner)
                await _notify.NotifyUserAsync(owner, "review.received", "Member", new Dictionary<string, string?> { ["rating"] = itemRating.ToString(), ["headline"] = headline }, "/member/reviews");
            return id;
        }
        catch (Exception ex) when (SqlErrors.IsDuplicate(ex)) { throw new BusinessException("You've already reviewed this booking."); }
    }

    public async Task RespondToReviewAsync(int reviewId, int userId, string body)
    {
        body = Validation.Clean(body, 1000);
        if (body.Length < 5) throw new BusinessException("Write a short response.");
        var ok = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Reviews WHERE ReviewId = @reviewId AND SubjectUserId = @userId AND Status = N'Published'", new { reviewId, userId });
        if (ok == 0) throw new BusinessException("Review not found.");
        try { await _db.ExecuteAsync("INSERT INTO dbo.ReviewResponses (ReviewId, UserId, Body) VALUES (@reviewId, @userId, @body)", new { reviewId, userId, body }); }
        catch (Exception ex) when (SqlErrors.IsDuplicate(ex)) { throw new BusinessException("You've already responded to this review."); }
    }

    public async Task RecalculateRatingsAsync(int listingId, int? ownerUserId)
    {
        await _db.ExecuteAsync(@"UPDATE dbo.Listings SET Rating = COALESCE((SELECT CAST(AVG(CAST(ItemRating AS decimal(5,2))) AS decimal(3,2)) FROM dbo.Reviews WHERE ListingId = @listingId AND Direction = N'RenterToOwner' AND Status = N'Published'), 0),
                                 ReviewCount = (SELECT COUNT(1) FROM dbo.Reviews WHERE ListingId = @listingId AND Direction = N'RenterToOwner' AND Status = N'Published') WHERE ListingId = @listingId", new { listingId });
        if (ownerUserId is { } o)
            await _db.ExecuteAsync(@"UPDATE dbo.MemberProfiles SET Rating = COALESCE((SELECT CAST(AVG(CAST(COALESCE(ServiceRating, ItemRating) AS decimal(5,2))) AS decimal(3,2)) FROM dbo.Reviews WHERE SubjectUserId = @o AND Direction = N'RenterToOwner' AND Status = N'Published'), 0),
                                     RatingCount = (SELECT COUNT(1) FROM dbo.Reviews WHERE SubjectUserId = @o AND Direction = N'RenterToOwner' AND Status = N'Published') WHERE UserId = @o", new { o });
    }

    public Task MarkNotificationsReadAsync(int? userId, int? staffId, long? notificationId) =>
        _db.ExecuteAsync(@"UPDATE dbo.Notifications SET IsRead = 1 WHERE IsRead = 0 AND (@id IS NULL OR NotificationId = @id)
                           AND ((@userId IS NOT NULL AND UserId = @userId) OR (@staffId IS NOT NULL AND StaffId = @staffId))", new { userId, staffId, id = notificationId });
}
