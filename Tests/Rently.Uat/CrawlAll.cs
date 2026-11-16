using System.Text.RegularExpressions;
using static Uat.S;

namespace Uat;

/// <summary>Phase 4: open every reachable page as every role, every report, and the exports.</summary>
public static class CrawlAll
{
    public static async Task Run()
    {
        Admin = await As("admin@rently.test", staff: true);

        Report.Area = "Crawl: public website";
        await Crawler.Run(new Web("crawler-anon"), "/", "/", 300);

        Report.Area = "Crawl: customer portal";
        await Crawler.Run(await As("sara@rently.test"), "/customer", "/customer", 300);
        await Crawler.Run(await As("customer@rently.test"), "/customer/bookings", "/customer", 200);

        Report.Area = "Crawl: member portal";
        await Crawler.Run(await As("fatima@rently.test"), "/member", "/member", 300);
        await Crawler.Run(await As("noura@rently.test"), "/member/bookings", "/member", 200);

        Report.Area = "Crawl: admin portal";
        await Crawler.Run(Admin, "/admin", "/admin", 900);

        Report.Area = "Admin route coverage";
        await Step("Every admin GET route without parameters opens", async () =>
        {
            var repo = Environment.GetEnvironmentVariable("RENTLY_REPO") ?? Path.GetFullPath(Path.Combine(Data.ProjectDir, "..", ".."));
            var routes = new SortedSet<string>();
            foreach (var file in Directory.GetFiles(Path.Combine(repo, "Rently", "Areas", "Admin", "Controllers"), "*.cs"))
            {
                string prefix = "";
                foreach (var line in File.ReadLines(file))
                {
                    var cls = Regex.Match(line, @"^\s*\[Route\(""([^""]+)""\)\]");
                    if (cls.Success) { prefix = cls.Groups[1].Value; continue; }
                    var get = Regex.Match(line, @"\[HttpGet\(""([^""]*)""\)");
                    if (!get.Success) continue;
                    var t = get.Groups[1].Value;
                    var full = t.StartsWith('/') ? t : "/" + prefix + (t.Length > 0 ? "/" + t : "");
                    if (!full.Contains('{')) routes.Add(full);
                }
            }
            var bad = 0;
            foreach (var r in routes.Where(r => !r.Contains("logout") && !r.EndsWith(".csv")))
            {
                var p = await Admin.Get(r);
                if (p.IsErrorPage || p.Status >= 400) { bad++; Report.Fail("Admin route opens: " + r, $"{p.Status} \"{p.Title}\"", r); }
            }
            Report.Check(bad == 0, $"All {routes.Count} parameterless admin routes open", bad + " failing");
        });

        Report.Area = "Reports and exports";
        await Step("All reports open and export", async () =>
        {
            var idx = await Admin.Get("/admin/reports");
            var slugs = idx.Links.Select(l => Regex.Match(l, @"^/admin/reports/([a-z0-9-]+)").Groups[1].Value).Where(s => s.Length > 0).Distinct().ToList();
            Report.Check(slugs.Count >= 30, "Reports index lists all reports", slugs.Count + " reports");
            var from = D(LocalNow.Date.AddDays(-60)); var to = D(LocalNow.Date.AddDays(60));
            foreach (var s in slugs)
            {
                var p = await Admin.Get($"/admin/reports/{s}?from={from}&to={to}");
                Report.Check(!p.IsErrorPage && p.Status == 200, "Report opens: " + s, $"{p.Status} \"{p.Title}\"", p.Path);
            }
            foreach (var (path, fmt, type) in new[] { ($"/admin/reports/bookings-daily?from={from}&to={to}&export=csv", "csv", "text/csv"), ("/admin/bookings?export=xlsx", "xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
                                                    ("/admin/payments?export=pdf", "pdf", "application/pdf"), ("/admin/users?export=csv", "csv", "text/csv"), ("/admin/payouts/batch.csv", "csv", "text/csv") })
            {
                var d = await Admin.Download(path);
                Report.Check(d.Status == 200 && d.ContentType.StartsWith(type) && d.Length > 50, $"Export {fmt}: {path.Split('?')[0]}", $"{d.Status} {d.ContentType} {d.Length} bytes {d.FileName}");
            }
            var c = await As("sara@rently.test");
            var ce = await c.Download("/customer/bookings?export=csv");
            Report.Check(ce.Status == 200 && ce.ContentType.StartsWith("text/csv"), "Customer can export their own bookings", $"{ce.Status} {ce.ContentType}");
            var bid = await Db.Scalar<int>("SELECT TOP 1 b.BookingId FROM dbo.Bookings b JOIN dbo.Users u ON u.UserId = b.RenterUserId WHERE u.EmailNormalized = N'sara@rently.test' AND b.PaymentStatus <> N'Pending'");
            var rec = await c.Download($"/customer/bookings/{bid}/receipt");
            Report.Check(rec.Status == 200 && rec.ContentType == "application/pdf", "Customer downloads a PDF receipt", $"{rec.Status} {rec.ContentType} {rec.Length} bytes");
            var qr = await c.Download($"/customer/bookings/{bid}/qr");
            Report.Check(qr.Status == 200 && qr.ContentType.StartsWith("image/"), "Booking QR code image", $"{qr.Status} {qr.ContentType}");
            var m = await As("fatima@rently.test");
            var st = await m.Download($"/member/earnings/statement?month={LocalNow:yyyy-MM}");
            Report.Check(st.Status == 200 && st.ContentType == "application/pdf", "Member downloads a monthly earnings statement", $"{st.Status} {st.ContentType} {st.Length} bytes");
        });

        Report.Area = "Search";
        await Step("Admin global search", async () =>
        {
            foreach (var q in new[] { "Sara", "BK-", "Sony", "RN-" })
            {
                var p = await Admin.Get("/admin/search?q=" + Uri.EscapeDataString(q));
                Report.Check(!p.IsErrorPage && p.Status == 200 && p.Doc.QuerySelectorAll("a[href^='/admin/']").Length > 20, "Admin search finds results for '" + q + "'", p.Outcome);
            }
            var pub = await new Web("search").Get("/browse?q=tent&emirate=Abu%20Dhabi&sort=price-asc");
            Report.Check(!pub.IsErrorPage && pub.Contains("Coleman"), "Public search with filters finds the tent in Abu Dhabi", pub.Outcome);
        });
    }
}
