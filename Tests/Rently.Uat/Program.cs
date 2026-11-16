using System.Globalization;
using System.Text.RegularExpressions;
using Uat;

var phase = args.Length > 0 ? args[0] : "all";
if (args.Length > 1) Web.Base = args[1];
var outDir = Data.ProjectDir;
if (Environment.GetEnvironmentVariable("RENTLY_UAT_CONNECTION") is { Length: > 0 } cs) Db.Cs = cs;
if (!File.Exists(Data.Img("sony-a7iv-1.jpg"))) { Console.WriteLine("Generate the demo photos first: powershell -File Tests/Rently.Uat/make-images.ps1 -OutDir Tests/Rently.Uat/img"); return; }
Console.OutputEncoding = System.Text.Encoding.UTF8;

try
{
    if (phase is "all" or "seed") await Seed.Run();
    if (phase is "all" or "showcase") await Showcase.Run();
    if (phase is "all" or "lifecycle") await Lifecycle.Run();
    if (phase is "all" or "decline") await Lifecycle.Decline();
    if (phase is "all" or "checks") await Checks.Run();
    if (phase is "all" or "crawl") await CrawlAll.Run();
    if (phase is "all" or "finish") await Finish.Run();
}
catch (Exception ex)
{
    Report.Area = "Runner";
    Report.Fail("Unhandled exception in runner", ex.GetType().Name + ": " + ex.Message);
    Console.WriteLine(ex);
}
finally
{
    Report.Save(Path.Combine(outDir, $"results-{phase}.json"));
}

namespace Uat
{
    /// <summary>Shared state and helpers for all flows.</summary>
    public static class S
    {
        public static readonly Dictionary<string, Web> Users = new();
        public static Web Admin = null!;
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static readonly TimeZoneInfo Dubai = TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "Arabian Standard Time" : "Asia/Dubai");
        public static DateTime LocalNow => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Dubai);
        public static string Dt(DateTime local) => local.ToString("yyyy-MM-ddTHH:mm", Inv);
        public static string D(DateTime d) => d.ToString("yyyy-MM-dd", Inv);

        /// <summary>Runs a step; any exception becomes a FAIL instead of stopping the run.</summary>
        public static async Task Step(string name, Func<Task> f)
        {
            try { await f(); }
            catch (Exception ex) { Report.Fail(name, "runner exception: " + ex.Message); }
        }

        public static async Task<Web> As(string email, bool staff = false)
        {
            var key = (staff ? "staff:" : "") + email;
            if (Users.TryGetValue(key, out var w)) return w;
            w = new Web(email);
            var ok = await w.Login(email, Data.StrongPassword, staff, report: false) || await w.Login(email, Data.Password, staff, report: false);
            Report.Check(ok, $"Login {email}", ok ? "landed on " + w.Last?.Path : w.Last?.Outcome ?? "", w.Last?.Path);
            if (!ok) throw new Exception("cannot log in " + email);
            Users[key] = w;
            return w;
        }

        /// <summary>Checks that a POST ended in a success flash (or at least no error) and records the outcome.</summary>
        public static bool Ok(Page p, string @case, string? expectPathPrefix = null)
        {
            var ok = !p.IsErrorPage && p.FlashError is null && p.FormErrors is null && (expectPathPrefix is null || p.Path.StartsWith(expectPathPrefix, StringComparison.OrdinalIgnoreCase));
            Report.Check(ok, @case, p.Outcome, p.Path);
            return ok;
        }
        /// <summary>For negative tests: the action must be refused with a visible, friendly message (not a crash).</summary>
        public static bool Refused(Page p, string @case, string? mustContain = null)
        {
            var msg = p.FlashError ?? p.FormErrors;
            var ok = !p.IsErrorPage && msg is not null && (mustContain is null || msg.Contains(mustContain, StringComparison.OrdinalIgnoreCase));
            Report.Check(ok, @case, msg is null ? "NOT refused: " + p.Outcome : "refused: " + Page.Short(msg), p.Path);
            return ok;
        }

        public static Task<int> UserId(string email) => Db.Scalar<int>("SELECT UserId FROM dbo.Users WHERE EmailNormalized = @e", new { e = email });
        public static Task<int> ListingId(string name) => Db.Scalar<int>("SELECT TOP 1 ListingId FROM dbo.Listings WHERE Name = @n AND IsDeleted = 0 ORDER BY ListingId DESC", new { n = name });
        public static int IdFromPath(string path, string prefix) { var m = Regex.Match(path, Regex.Escape(prefix) + @"(\d+)"); return m.Success ? int.Parse(m.Groups[1].Value) : 0; }

        /// <summary>Books a listing through the real public flow: item page → reserve → checkout → sandbox payment.</summary>
        public static async Task<int> Book(Web w, int listingId, DateTime startLocal, int days, string label, string? promo = null, bool pay = true, int[]? chargeIds = null)
        {
            var item = await w.Get($"/item/{listingId}");
            if (item.IsErrorPage) { Report.Fail(label + ": item page", item.Outcome, item.Path); return 0; }
            var key = item.Doc.QuerySelector("input[name=IdempotencyKey]")?.GetAttribute("value") ?? Guid.NewGuid().ToString("N");
            var fields = new List<(string, string?)> { ("ListingId", listingId.ToString()), ("StartLocal", Dt(startLocal)), ("EndLocal", Dt(startLocal.AddDays(days))), ("PromoCode", promo), ("IdempotencyKey", key), ("AcceptTerms", "true") };
            foreach (var c in chargeIds ?? Array.Empty<int>()) fields.Add(("ChargeIds", c.ToString()));
            var res = await w.PostWithToken(item.Token, "/checkout/reserve", fields);
            var id = IdFromPath(res.Path, "/checkout/");
            if (id == 0) { Report.Fail(label + ": reserve", res.Outcome, res.Path); return 0; }
            Report.Pass(label + ": reserved", $"BK-{id}, held for checkout", res.Path);
            if (!pay) return id;
            var go = await w.PostWithToken(res.Token, $"/checkout/{id}/pay", Array.Empty<(string, string?)>());
            if (!go.Path.StartsWith("/checkout/sandbox/")) { Report.Fail(label + ": open payment page", go.Outcome, go.Path); return id; }
            var done = await w.PostWithToken(go.Token, go.Path, new[] { ("outcome", (string?)"success") });
            Report.Check(done.Path.StartsWith($"/customer/bookings/{id}"), label + ": sandbox payment", done.Outcome, done.Path);
            return id;
        }

        /// <summary>Moves a booking in time (demo data ageing): shifts start/end and its calendar block by <paramref name="hours"/>.</summary>
        public static async Task Shift(int bookingId, double hours)
        {
            var m = (int)Math.Round(hours * 60);
            await Db.Exec(@"UPDATE dbo.Bookings SET StartUtc = DATEADD(MINUTE, @m, StartUtc), EndUtc = DATEADD(MINUTE, @m, EndUtc),
                                OwnerResponseDueUtc = CASE WHEN OwnerResponseDueUtc IS NULL THEN NULL ELSE DATEADD(MINUTE, @m, OwnerResponseDueUtc) END WHERE BookingId = @id;
                            UPDATE dbo.AvailabilityBlocks SET StartUtc = DATEADD(MINUTE, @m, StartUtc), EndUtc = DATEADD(MINUTE, @m, EndUtc) WHERE BookingId = @id;", new { m, id = bookingId });
        }
        public static Task<string?> Status(int bookingId) => Db.Scalar<string>("SELECT Status FROM dbo.Bookings WHERE BookingId = @id", new { id = bookingId });

        /// <summary>Waits for the app's once-a-minute background jobs to run.</summary>
        public static async Task WaitForJobs(string why) { Console.WriteLine($"   … waiting 70 s for background jobs ({why})"); await Task.Delay(TimeSpan.FromSeconds(70)); }
    }
}
