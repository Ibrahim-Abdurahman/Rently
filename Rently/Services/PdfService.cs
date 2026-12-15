using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Rently.Data;
using Rently.Infrastructure;

namespace Rently.Services;

public interface IPdfService
{
    Task<byte[]?> BookingReceiptAsync(int bookingId, int? renterId, int? ownerId);
    Task<byte[]> MemberStatementAsync(int memberUserId, DateTime fromUtc, DateTime toUtc);
    byte[] Table(string title, string subtitle, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows);
    byte[] QrPng(string text);
}

public sealed class PdfService : IPdfService
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly Fmt _fmt;
    private readonly IConfiguration _cfg;
    private const string Brand = "#0B4A3F";

    private readonly ICurrencyService _cur;

    public PdfService(IDb db, ISettingsService s, IConfiguration cfg, ICurrencyService cur)
    {
        _db = db; _s = s; _cfg = cfg; _cur = cur; _fmt = new Fmt(s, cur);
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] QrPng(string text)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        return new PngByteQRCode(data).GetGraphic(8);
    }

    private void Header(IContainer c, string title, string subtitle)
    {
        c.Column(col =>
        {
            col.Item().Row(r =>
            {
                r.RelativeItem().Column(x =>
                {
                    x.Item().Text(_s.Get(SettingKeys.SiteName)).FontSize(20).Bold().FontColor(Brand);
                    x.Item().Text(_s.Get(SettingKeys.LegalName)).FontSize(9);
                    x.Item().Text(_s.Get(SettingKeys.Address)).FontSize(9);
                    if (_s.Get(SettingKeys.Trn).Length > 0) x.Item().Text("TRN " + _s.Get(SettingKeys.Trn)).FontSize(9);
                });
                r.RelativeItem().AlignRight().Column(x =>
                {
                    x.Item().AlignRight().Text(title).FontSize(16).SemiBold();
                    x.Item().AlignRight().Text(subtitle).FontSize(9);
                });
            });
            col.Item().PaddingVertical(8).LineHorizontal(1).LineColor(Brand);
        });
    }

    private void Footer(IContainer c) =>
        c.Row(r =>
        {
            r.RelativeItem().Text(_s.Get(SettingKeys.SupportEmail) + "  ·  " + _s.Get(SettingKeys.SupportPhone)).FontSize(8);
            r.RelativeItem().AlignRight().Text(t => { t.Span("Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages(); });
        });

    public async Task<byte[]?> BookingReceiptAsync(int bookingId, int? renterId, int? ownerId)
    {
        var b = await _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName, l.PublicRef, u.FullName AS RenterName, u.Email AS RenterEmail, i.InvoiceNo, i.IssuedUtc,
                                             COALESCE(mp.DisplayName, N'Rently') AS OwnerName
                                             FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Users u ON u.UserId = b.RenterUserId
                                             LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = b.OwnerUserId
                                             LEFT JOIN dbo.InvoiceRecords i ON i.BookingId = b.BookingId AND i.PaymentId = (SELECT MIN(PaymentId) FROM dbo.InvoiceRecords x WHERE x.BookingId = b.BookingId)
                                             WHERE b.BookingId = @bookingId", new { bookingId });
        if (b is null) return null;
        if (renterId is { } r && b.Int("RenterUserId") != r) return null;
        if (ownerId is { } o && b.IntOrNull("OwnerUserId") != o) return null;
        if (b.Str("PaymentStatus") == "Pending") return null;
        var payments = await _db.QueryAsync("SELECT PaymentRef, Purpose, Amount, Provider, Mode, Method, CardLast4, PaidUtc, Status FROM dbo.Payments WHERE BookingId = @bookingId AND Status <> N'Pending' ORDER BY PaymentId", new { bookingId });
        var refunds = await _db.QueryAsync("SELECT RefundRef, Kind, Amount, Status, CompletedUtc FROM dbo.Refunds WHERE BookingId = @bookingId AND Status IN (N'Pending', N'Completed') ORDER BY RefundId", new { bookingId });
        var sandbox = payments.Any(p => p.Str("Provider") == "Sandbox");
        var qr = QrPng($"{(_cfg["Rently:PublicBaseUrl"] ?? "").TrimEnd('/')}/customer/bookings/{bookingId}");

        return Document.Create(c => c.Page(p =>
        {
            p.Size(PageSizes.A4);
            p.Margin(36);
            p.DefaultTextStyle(x => x.FontSize(10));
            p.Header().Element(h => Header(h, b.Has("InvoiceNo") ? "Tax invoice / receipt" : "Booking receipt", (b.StrOrNull("InvoiceNo") ?? b.Str("BookingRef")) + "  ·  " + _fmt.Date(b.DateOrNull("IssuedUtc") ?? b.Date("CreatedUtc"))));
            p.Content().Column(col =>
            {
                col.Spacing(8);
                if (sandbox) col.Item().Background("#FFF4D6").Padding(6).Text("SANDBOX – simulated payment. No money was charged. Not valid as a tax invoice.").Bold().FontColor("#8A5A00");
                col.Item().Row(r =>
                {
                    r.RelativeItem().Column(x =>
                    {
                        x.Item().Text("Billed to").SemiBold();
                        x.Item().Text(b.Str("RenterName"));
                        x.Item().Text(b.Str("RenterEmail")).FontSize(9);
                    });
                    r.RelativeItem().Column(x =>
                    {
                        x.Item().Text("Rental").SemiBold();
                        x.Item().Text($"{b.Str("ListingName")} ({b.Str("PublicRef")})");
                        x.Item().Text($"Booking {b.Str("BookingRef")} · owner: {b.Str("OwnerName")}").FontSize(9);
                        x.Item().Text($"{_fmt.DateTime(b.Date("StartUtc"))} → {_fmt.DateTime(b.Date("EndUtc"))}").FontSize(9);
                    });
                    r.ConstantItem(80).Image(qr);
                });
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(cd => { cd.RelativeColumn(); cd.ConstantColumn(110); });
                    t.Header(h => { h.Cell().BorderBottom(1).PaddingBottom(4).Text("Description").SemiBold(); h.Cell().BorderBottom(1).PaddingBottom(4).AlignRight().Text("Amount").SemiBold(); });
                    void Line(string label, decimal v) { t.Cell().PaddingVertical(3).Text(label); t.Cell().PaddingVertical(3).AlignRight().Text(_fmt.Money(v, b.Str("Currency"))); }
                    Line($"Rental – {b.Str("PriceBasis")}", b.Dec("RentalAmount"));
                    if (b.Dec("DiscountAmount") > 0) Line("Discount", -b.Dec("DiscountAmount"));
                    if (b.Dec("AdditionalFees") > 0) Line("Additional charges", b.Dec("AdditionalFees"));
                    Line("Service fee", b.Dec("ServiceFee"));
                    Line($"VAT {b.Dec("VatRate"):0.##}%", b.Dec("VatAmount"));
                    t.Cell().BorderBottom(1).PaddingVertical(3).Text("Total rental charges").Bold();
                    t.Cell().BorderBottom(1).PaddingVertical(3).AlignRight().Text(_fmt.Money(b.Dec("TotalAmount"), b.Str("Currency"))).Bold();
                    if (b.Dec("DepositAmount") > 0) Line("Security deposit (refundable – not a charge, held separately)", b.Dec("DepositAmount"));
                    if (b.Dec("LateFeeAmount") > 0) Line("Late return fee (taken from deposit)", b.Dec("LateFeeAmount"));
                    // Bookings made from another market are charged in that market's currency at the rate frozen on the booking.
                    var chargeCur = _cur.ChargeCurrencyOf(b);
                    if (!chargeCur.IsBase)
                    {
                        t.Cell().PaddingVertical(3).Text($"Charged in {chargeCur.Code} (1 {chargeCur.Code} = {b.Dec("ChargeFxRate"):0.####} {b.Str("Currency")}; tax country {b.StrOrNull("TaxCountry")})").FontSize(9);
                        t.Cell().PaddingVertical(3).AlignRight().Text(_cur.Charged(b, b.Dec("TotalAmount") + b.Dec("DepositAmount"))).FontSize(9).SemiBold();
                    }
                });
                col.Item().PaddingTop(6).Text("Payments").SemiBold();
                foreach (var pay in payments)
                    col.Item().Text($"{pay.Str("PaymentRef")} · {pay.Str("Purpose")} · {_fmt.Money(pay.Dec("Amount"))} · {pay.Str("Provider")} ({pay.Str("Mode")}) {pay.Str("Method")} {(pay.Has("CardLast4") ? "•••• " + pay.Str("CardLast4") : "")} · {pay.Str("Status")} {_fmt.DateTime(pay.DateOrNull("PaidUtc"))}").FontSize(9);
                if (refunds.Count > 0)
                {
                    col.Item().PaddingTop(6).Text("Refunds").SemiBold();
                    foreach (var rf in refunds) col.Item().Text($"{rf.Str("RefundRef")} · {rf.Str("Kind")} · {_fmt.Money(rf.Dec("Amount"))} · {rf.Str("Status")} {_fmt.Date(rf.DateOrNull("CompletedUtc"))}").FontSize(9);
                }
                col.Item().PaddingTop(10).Text("The security deposit is held on behalf of the owner and returned after a successful return, minus any approved deductions. It is not rent, revenue or commission.").FontSize(8).Italic();
            });
            p.Footer().Element(Footer);
        })).GeneratePdf();
    }

    public async Task<byte[]> MemberStatementAsync(int memberUserId, DateTime fromUtc, DateTime toUtc)
    {
        var m = await _db.QuerySingleAsync("SELECT u.FullName, u.Email, p.DisplayName FROM dbo.Users u LEFT JOIN dbo.MemberProfiles p ON p.UserId = u.UserId WHERE u.UserId = @memberUserId", new { memberUserId });
        var rows = await _db.QueryAsync(@"SELECT e.EarningId, b.BookingRef, l.Name, b.StartUtc, e.RentalAmount, e.CommissionRate, e.CommissionAmount, e.Adjustments, e.NetAmount, e.Status
                                          FROM dbo.MemberEarnings e JOIN dbo.Bookings b ON b.BookingId = e.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId
                                          WHERE e.MemberUserId = @memberUserId AND e.CreatedUtc >= @fromUtc AND e.CreatedUtc < @toUtc ORDER BY e.CreatedUtc", new { memberUserId, fromUtc, toUtc });
        var payouts = await _db.QueryAsync("SELECT PayoutRef, Amount, Status, BankReference, CompletedUtc FROM dbo.MemberPayouts WHERE MemberUserId = @memberUserId AND RequestedUtc >= @fromUtc AND RequestedUtc < @toUtc ORDER BY PayoutId", new { memberUserId, fromUtc, toUtc });
        return Document.Create(c => c.Page(p =>
        {
            p.Size(PageSizes.A4);
            p.Margin(32);
            p.DefaultTextStyle(x => x.FontSize(9));
            p.Header().Element(h => Header(h, "Member earnings statement", $"{_fmt.Date(fromUtc)} – {_fmt.Date(toUtc.AddDays(-1))}"));
            p.Content().Column(col =>
            {
                col.Spacing(6);
                col.Item().Text($"{m?.Str("DisplayName")} ({m?.Str("FullName")}, {m?.Str("Email")})").SemiBold();
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(cd => { cd.ConstantColumn(70); cd.RelativeColumn(); cd.ConstantColumn(60); cd.ConstantColumn(65); cd.ConstantColumn(60); cd.ConstantColumn(55); cd.ConstantColumn(65); cd.ConstantColumn(55); });
                    t.Header(h =>
                    {
                        foreach (var x in new[] { "Booking", "Item", "Date", "Rental", "Commission", "Adj.", "Net", "Status" }) h.Cell().BorderBottom(1).PaddingBottom(3).Text(x).SemiBold();
                    });
                    foreach (var r in rows)
                    {
                        t.Cell().Text(r.Str("BookingRef")); t.Cell().Text(r.Str("Name")); t.Cell().Text(_fmt.Date(r.Date("StartUtc")));
                        t.Cell().AlignRight().Text(_fmt.Money(r.Dec("RentalAmount"))); t.Cell().AlignRight().Text($"{_fmt.Money(r.Dec("CommissionAmount"))}");
                        t.Cell().AlignRight().Text(_fmt.Money(r.Dec("Adjustments"))); t.Cell().AlignRight().Text(_fmt.Money(r.Dec("NetAmount"))); t.Cell().Text(r.Str("Status"));
                    }
                });
                col.Item().AlignRight().Text($"Total rental {_fmt.Money(rows.Sum(r => r.Dec("RentalAmount")))} · commission {_fmt.Money(rows.Sum(r => r.Dec("CommissionAmount")))} · net {_fmt.Money(rows.Where(r => r.Str("Status") != "Cancelled").Sum(r => r.Dec("NetAmount")))}").Bold();
                col.Item().PaddingTop(8).Text("Payouts").SemiBold();
                foreach (var po in payouts) col.Item().Text($"{po.Str("PayoutRef")} · {_fmt.Money(po.Dec("Amount"))} · {po.Str("Status")} · {po.Str("BankReference")} {_fmt.Date(po.DateOrNull("CompletedUtc"))}");
                if (payouts.Count == 0) col.Item().Text("No payouts in this period.").Italic();
            });
            p.Footer().Element(Footer);
        })).GeneratePdf();
    }

    public byte[] Table(string title, string subtitle, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows) =>
        Document.Create(c => c.Page(p =>
        {
            p.Size(headers.Count > 6 ? PageSizes.A4.Landscape() : PageSizes.A4);
            p.Margin(28);
            p.DefaultTextStyle(x => x.FontSize(8));
            p.Header().Element(h => Header(h, title, subtitle));
            p.Content().Table(t =>
            {
                t.ColumnsDefinition(cd => { foreach (var _ in headers) cd.RelativeColumn(); });
                t.Header(h => { foreach (var x in headers) h.Cell().Background("#EEF3F1").Padding(3).Text(x).SemiBold(); });
                foreach (var r in rows)
                    foreach (var cell in r) t.Cell().BorderBottom(1).BorderColor("#E5E7EB").Padding(3).Text(cell);
            });
            p.Footer().Element(Footer);
        })).GeneratePdf();
}
