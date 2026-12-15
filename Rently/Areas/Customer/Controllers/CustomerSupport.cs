using Rently.Data;

namespace Rently.Areas.Customer;

/// <summary>List definitions and view models for the customer portal. All lists are scoped by @uid.</summary>
public static class CustomerLists
{
    private const string ImageApply = "OUTER APPLY (SELECT TOP 1 i.FileId AS Img, i.StaticPath AS ImgPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY i.SortOrder) img";

    public static ListDef Bookings(int uid) => new()
    {
        Name = "My bookings",
        Select = $@"SELECT b.BookingId, b.BookingRef, l.Name AS Item, img.Img, img.ImgPath, b.OwnerType, b.StartUtc, b.EndUtc,
                    b.TotalAmount + b.DepositAmount AS PaidTotal, b.Status, b.CreatedUtc
                    FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId {ImageApply}",
        Where = "b.RenterUserId = @uid",
        BaseArgs = new() { ["uid"] = uid },
        SearchSql = new[] { "b.BookingRef", "l.Name" },
        DateSql = "b.StartUtc",
        StatusSql = "Status",
        Tabs = new[]
        {
            new StatusTab("all", "All", Array.Empty<string>()),
            new StatusTab("upcoming", "Upcoming", new[] { "Pending Owner Approval", "Confirmed", "Ready for Pickup" }),
            new StatusTab("active", "Active", new[] { "Active Rental", "Extension Requested", "Return Due", "Overdue" }),
            new StatusTab("past", "Past", new[] { "Returned", "Completed", "Disputed" }),
            new StatusTab("cancelled", "Cancelled", new[] { "Cancelled", "Rejected", "Expired", "Refund Pending", "Refunded" }),
        },
        Columns = new[]
        {
            new Col("Item", "Item", ColKind.Item, SubKey: "BookingRef", ImageKey: "Img"),
            new Col("OwnerType", "Owner", ColKind.Ownership, Sortable: false),
            new Col("StartUtc", "Pickup", ColKind.DateTime),
            new Col("EndUtc", "Return", ColKind.DateTime),
            new Col("PaidTotal", "Total incl. deposit", ColKind.Money),
            new Col("Status", "Status", ColKind.Status),
        },
        DefaultSort = "x.StartUtc DESC",
    };

    public static ListDef Payments(int uid) => new()
    {
        Name = "My payments",
        Select = @"SELECT p.PaymentId, p.PaymentRef, b.BookingId, b.BookingRef, l.Name AS Item, p.Purpose, p.Provider, p.Mode, p.Amount, p.DepositPortion,
                   p.RefundedAmount, p.Status, COALESCE(p.PaidUtc, p.CreatedUtc) AS PaymentDate
                   FROM dbo.Payments p JOIN dbo.Bookings b ON b.BookingId = p.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId",
        Where = "b.RenterUserId = @uid",
        BaseArgs = new() { ["uid"] = uid },
        SearchSql = new[] { "p.PaymentRef", "b.BookingRef", "l.Name" },
        DateSql = "p.CreatedUtc",
        StatusSql = "Status",
        Tabs = new[]
        {
            new StatusTab("all", "All", Array.Empty<string>()),
            new StatusTab("successful", "Successful", new[] { "Successful" }),
            new StatusTab("refunded", "Refunded", new[] { "Refunded", "Partially refunded" }),
            new StatusTab("failed", "Failed or cancelled", new[] { "Failed", "Cancelled", "Pending" }),
        },
        Columns = new[]
        {
            new Col("PaymentRef", "Payment", LinkFormat: "/customer/bookings/{BookingId}"),
            new Col("BookingRef", "Booking", LinkFormat: "/customer/bookings/{BookingId}"),
            new Col("Item", "Item"),
            new Col("Purpose", "For"),
            new Col("Provider", "Method", Sortable: false),
            new Col("Amount", "Amount", ColKind.Money),
            new Col("DepositPortion", "Of which deposit", ColKind.Money),
            new Col("RefundedAmount", "Refunded", ColKind.Money),
            new Col("Status", "Status", ColKind.Status),
            new Col("PaymentDate", "Date", ColKind.DateTime),
        },
        DefaultSort = "x.PaymentDate DESC",
    };

    public static ListDef Notifications(int uid) => new()
    {
        Name = "Notifications",
        Select = @"SELECT n.NotificationId, n.Title, n.Body, n.Link, n.CreatedUtc, CASE WHEN n.IsRead = 1 THEN N'Read' ELSE N'Unread' END AS ReadState
                   FROM dbo.Notifications n",
        Where = "n.UserId = @uid AND n.IsDeleted = 0",
        BaseArgs = new() { ["uid"] = uid },
        SearchSql = new[] { "n.Title", "n.Body" },
        StatusSql = "ReadState",
        Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("unread", "Unread", new[] { "Unread" }) },
        Columns = new[]
        {
            new Col("Title", "Notification"),
            new Col("Body", "Details", Sortable: false),
            new Col("CreatedUtc", "Received", ColKind.DateTime),
            new Col("ReadState", "Status", ColKind.Status),
        },
        DefaultSort = "x.NotificationId DESC",
    };

    /// <summary>Stored document types. "National ID" is shown as the operating country's document (Emirates ID, Aadhaar card…) via Fmt.DocLabel.</summary>
    public static readonly string[] DocTypes = { "National ID (front)", "National ID (back)", "Passport", "Residence visa", "Driving licence", "Selfie" };
    public static readonly string[] IssueTypes = { "Item not available at pickup", "Owner didn't show up", "Item damaged or faulty", "Missing parts or accessories", "Item not as described", "Payment or refund question", "Safety concern", "Other" };
    private static readonly string[] HandoverIssueTypes = { "Item not available at pickup", "Owner didn't show up", "Item damaged or faulty", "Missing parts or accessories" };

    /// <summary>Issue types that make sense for this booking now: pickup/handover problems only from the pickup window
    /// (12 hours before pickup, the same rule as confirming pickup) onwards.</summary>
    public static string[] IssueTypesFor(Rently.Data.Row booking) =>
        DateTime.UtcNow >= booking.Date("StartUtc").AddHours(-12) ? IssueTypes : IssueTypes.Except(HandoverIssueTypes).ToArray();
    public static readonly string[] CancelReasons = { "My plans changed", "Booked the wrong dates", "Found an alternative", "Owner asked me to cancel", "Other" };
    public static readonly string[] Conditions = { "Good – as described", "Minor wear noted", "Damage noted", "Parts missing" };

    /// <summary>Event keys a customer can control, with friendly labels.</summary>
    public static readonly (string Key, string Label)[] PreferenceEvents =
    {
        ("booking.confirmed", "Booking confirmed"), ("booking.cancelled", "Booking cancelled"), ("reminder.pickup", "Pickup reminders"),
        ("reminder.return", "Return reminders"), ("booking.overdue", "Overdue rental alerts"), ("refund.completed", "Refunds and deposit returns"),
        ("message.new", "New messages"), ("extension.approved", "Extension decisions"), ("dispute.resolved", "Claim decisions"),
    };
}

public sealed class DashboardVm
{
    public required Row User { get; init; }
    public int UpcomingPickups { get; init; }
    public int ActiveRentals { get; init; }
    public decimal DepositsHeld { get; init; }
    public int UnreadMessages { get; init; }
    public Row? NextBooking { get; init; }
    public bool HasVerifiedId { get; init; }
    public bool HasPendingDocument { get; init; }
    public List<Row> Notifications { get; init; } = new();
    public Row? Application { get; init; }
}

public sealed class BookingDetailVm
{
    public required Row Booking { get; init; }
    public List<Row> History { get; init; } = new();
    public List<Row> Payments { get; init; } = new();
    public List<Row> Refunds { get; init; } = new();
    public Row? Deposit { get; init; }
    public List<Row> Extensions { get; init; } = new();
    public List<Row> Disputes { get; init; } = new();
    public List<Row> Evidence { get; init; } = new();
    public List<Row> Handovers { get; init; } = new();
    public List<Row> Cases { get; init; } = new();
    public Row? MyReview { get; init; }
    public Rently.Services.Pricing.RefundSplit? CancelPreview { get; init; }
    public List<Row> Charges { get; init; } = new();
}

public sealed class ProfileVm
{
    public required Row User { get; init; }
    public string[] Emirates { get; init; } = Array.Empty<string>();
    public bool SmsEnabled { get; init; }
}

public sealed class SecurityVm
{
    public List<Row> Sessions { get; init; } = new();
    public List<Row> Attempts { get; init; } = new();
    public Guid CurrentSession { get; init; }
    public Row? User { get; init; }
}

public sealed class BecomeMemberVm
{
    public Row? Application { get; init; }
    public bool Enabled { get; init; }
    public string[] Emirates { get; init; } = Array.Empty<string>();
    public Dictionary<string, string?> Form { get; init; } = new();
    public bool IdentityVerified { get; init; }
}

public sealed class MessagesVm
{
    public List<Row> Conversations { get; init; } = new();
    public Row? Conversation { get; init; }
    public List<Row> Messages { get; init; } = new();
}
