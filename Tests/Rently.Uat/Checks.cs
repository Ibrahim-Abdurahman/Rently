using static Uat.S;

namespace Uat;

/// <summary>Phase 3: who can see and do what, privacy, language, sessions.</summary>
public static class Checks
{
    public static async Task Run()
    {
        Admin = await As("admin@rently.test", staff: true);

        Report.Area = "Access control";
        await Step("Customers and members see only their own records", async () =>
        {
            var omarBooking = await Db.Scalar<int>("SELECT TOP 1 b.BookingId FROM dbo.Bookings b JOIN dbo.Users u ON u.UserId = b.RenterUserId WHERE u.EmailNormalized = N'omar@rently.test'");
            var sara = await As("sara@rently.test");
            var p = await sara.Get($"/customer/bookings/{omarBooking}");
            Report.Check(p.Status == 404 || p.IsErrorPage, "Customer can't open another customer's booking", p.Outcome, p.Path);
            var r = await sara.Download($"/customer/bookings/{omarBooking}/receipt");
            Report.Check(r.Status == 404 || r.ContentType != "application/pdf", "Customer can't download another customer's receipt", $"{r.Status} {r.ContentType}");
            var fatimaBooking = await Db.Scalar<int>("SELECT TOP 1 b.BookingId FROM dbo.Bookings b JOIN dbo.Users u ON u.UserId = b.OwnerUserId WHERE u.EmailNormalized = N'fatima@rently.test'");
            var khalid = await As("khalid@rently.test");
            var m = await khalid.Get($"/member/bookings/{fatimaBooking}");
            Report.Check(m.Status == 404 || m.IsErrorPage, "Member can't open another member's booking", m.Outcome, m.Path);
            var rahulListing = await ListingId("Bosch Professional Hammer Drill");
            var e = await khalid.Get($"/member/listings/{rahulListing}/edit");
            Report.Check(e.Status == 404 || e.IsErrorPage || e.Path != $"/member/listings/{rahulListing}/edit", "Member can't edit another member's listing", e.Outcome, e.Path);
            var tamper = await khalid.PostWithToken((await khalid.Get("/member/locations")).Token, "/member/locations/save", new[] { ("MemberLocationId", (string?)(await Db.Scalar<int>("SELECT TOP 1 MemberLocationId FROM dbo.MemberLocations ml JOIN dbo.Users u ON u.UserId = ml.UserId WHERE u.EmailNormalized = N'rahul@rently.test'")).ToString()),
                ("Name", "Hijack"), ("Address", "Somewhere far away 123"), ("PublicArea", "X"), ("Emirate", "Dubai") });
            Report.Check(!tamper.IsErrorPage && tamper.FlashError is not null, "Editing another member's pickup location is refused politely (no server error)", tamper.Outcome, tamper.Path);
            var cust = await sara.Get("/admin");
            Report.Check(cust.Path.StartsWith("/admin/login"), "A customer session gives no access to the admin portal", cust.Path);
        });

        await Step("Staff roles limit access", async () =>
        {
            async Task Expect(string email, string path, bool allowed)
            {
                var w = await As(email, staff: true);
                var p = await w.Get(path);
                var denied = p.Status == 403 || p.Title.StartsWith("Access denied");
                Report.Check(allowed ? !denied && !p.IsErrorPage : denied, $"{email.Split('@')[0]} {(allowed ? "can" : "cannot")} open {path}", $"{p.Status} \"{p.Title}\"", path);
            }
            await Expect("support@rently.test", "/admin/cases", true);
            await Expect("support@rently.test", "/admin/payouts", false);
            await Expect("support@rently.test", "/admin/staff", false);
            await Expect("finance@rently.test", "/admin/payouts", true);
            await Expect("finance@rently.test", "/admin/roles", false);
            await Expect("weekend@rently.test", "/admin/operations/pickups", true);
            await Expect("weekend@rently.test", "/admin/refunds", false);
            await Expect("weekend@rently.test", "/admin/settings/general", false);
            await Expect("content@rently.test", "/admin/cms/banners", true);
            await Expect("content@rently.test", "/admin/users", false);
            await Expect("listings@rently.test", "/admin/listings?status=pending", true);
            var sup = await As("support@rently.test", staff: true);
            var ex = await sup.Download("/admin/payments?export=csv");
            Report.Check(ex.Status == 403 || ex.ContentType != "text/csv", "Support can't export payments", $"{ex.Status} {ex.ContentType}");
            var menu = await sup.Get("/admin");
            Report.Check(!menu.Html.Contains("href=\"/admin/payouts\""), "Admin menu hides modules the role can't use");
        });

        Report.Area = "Privacy and security";
        await Step("Private files and webhook", async () =>
        {
            var doc = await Db.Scalar<Guid>("SELECT TOP 1 FileId FROM dbo.UserDocuments WHERE FileId IS NOT NULL");
            var anon = new Web("anon-files");
            var a = await anon.Download($"/files/{doc}");
            Report.Check(a.Status is 404 or 302 || a.ContentType.StartsWith("text/html"), "Anonymous visitor can't download an ID document", $"{a.Status} {a.ContentType}");
            var other = await As("omar@rently.test");
            var o = await other.Download($"/files/{doc}");
            Report.Check(o.Status == 404 || o.ContentType.StartsWith("text/html"), "Another customer can't download someone's ID document", $"{o.Status} {o.ContentType}");
            var staffDoc = await Admin.Download($"/admin/files/{doc}");
            Report.Check(staffDoc.Status == 200 && staffDoc.ContentType.StartsWith("image/"), "Staff with Users permission can view the ID document", $"{staffDoc.Status} {staffDoc.ContentType}");
            var listingImg = await Db.Scalar<Guid>("SELECT TOP 1 FileId FROM dbo.ListingImages");
            var li = await anon.Download($"/files/{listingImg}");
            Report.Check(li.Status == 200 && li.ContentType.StartsWith("image/"), "Listing photos are public", $"{li.Status} {li.ContentType}");
            using var http = new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true }) { BaseAddress = new Uri(Web.Base) };
            var wh = await http.PostAsync("/payments/webhook/stripe", new StringContent("{\"id\":\"evt_fake\",\"type\":\"checkout.session.completed\"}"));
            Report.Check((int)wh.StatusCode is 400 or 503, "Unsigned Stripe webhook is rejected", ((int)wh.StatusCode).ToString());
        });

        await Step("Login protection and sessions", async () =>
        {
            var w = new Web("bad-login");
            var p = await w.Post("/account/login", "/account/login", new[] { ("email", (string?)"sara@rently.test"), ("password", "wrong-password") });
            Report.Check(p.Path.StartsWith("/account/login") && (p.FormErrors ?? p.FlashError ?? p.Text).Contains("incorrect", StringComparison.OrdinalIgnoreCase), "Wrong password shows a generic error", p.Outcome);
            var u = await w.Post("/account/login", "/account/login", new[] { ("email", (string?)"nobody@rently.test"), ("password", "wrong-password") });
            Report.Check((u.FormErrors ?? u.FlashError ?? "") == (p.FormErrors ?? p.FlashError ?? ""), "Unknown email shows the same error (no account enumeration)", u.Outcome);
            var s = new Web("logout-test");
            if (!await s.Login("james@rently.test", Data.StrongPassword, report: false)) await s.Login("james@rently.test", Data.Password); // a finished run has reset demo passwords
            var lo = await s.Get("/account/logout");
            await s.PostWithToken(lo.Token, "/account/logout", Array.Empty<(string, string?)>());
            var after = await s.Get("/customer");
            Report.Check(after.Path.StartsWith("/account/login"), "After logout the portal requires login again", after.Path);
            var reg = await new Web("reg-weak").Post("/account/register", "/account/register", new[] { ("FullName", (string?)"Weak Pass"), ("Email", "weak@rently.test"), ("Mobile", "+971501234000"), ("Country", "United Arab Emirates"), ("Password", "password123"), ("ConfirmPassword", "password123"), ("AcceptTerms", "true"), ("Confirm18", "true") });
            Refused(reg, "Registration with a weak/common password is refused");
            var dup = await new Web("reg-dup").Post("/account/register", "/account/register", new[] { ("FullName", (string?)"Sara Again"), ("Email", "sara@rently.test"), ("Mobile", "+971501234001"), ("Country", "United Arab Emirates"), ("Password", Data.StrongPassword), ("ConfirmPassword", Data.StrongPassword), ("AcceptTerms", "true"), ("Confirm18", "true") });
            Refused(dup, "Registering an email that already exists is refused");
            var newbie = new Web("unverified");
            var nr = await newbie.Post("/account/register", "/account/register", new[] { ("FullName", (string?)"New Renter"), ("Email", "newrenter@rently.test"), ("Mobile", "+971501234002"), ("Country", "United Arab Emirates"), ("Password", Data.StrongPassword), ("ConfirmPassword", Data.StrongPassword), ("AcceptTerms", "true"), ("Confirm18", "true") });
            if (nr.Path.StartsWith("/customer") || await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.Users WHERE EmailNormalized = N'newrenter@rently.test'") > 0)
            {
                if (!nr.Path.StartsWith("/customer") && !await newbie.Login("newrenter@rently.test", Data.StrongPassword, report: false)) await newbie.Login("newrenter@rently.test", Data.Password);
                var lid = await ListingId("Yeti Tundra 65 Cooler"); var it = await newbie.Get($"/item/{lid}");
                var start = LocalNow.Date.AddDays(20).AddHours(10);
                Refused(await newbie.PostWithToken(it.Token, "/checkout/reserve", new[] { ("ListingId", (string?)lid.ToString()), ("StartLocal", Dt(start)), ("EndLocal", Dt(start.AddDays(1))), ("IdempotencyKey", Guid.NewGuid().ToString("N")), ("AcceptTerms", "true") }), "An unverified new user can't book until email and ID are verified", "verif");
            }
        });

        Report.Area = "Language (Arabic)";
        await Step("Arabic site and portal", async () =>
        {
            var w = new Web("arabic");
            var home = await w.Get("/");
            await w.PostWithToken(home.Token, "/lang", new[] { ("lang", (string?)"ar"), ("returnUrl", "/") });
            var ar = await w.Get("/");
            Report.Check(ar.Html.Contains("dir=\"rtl\"") && ar.Html.Contains("lang=\"ar\""), "Language switch to Arabic gives a right-to-left page");
            var cat = await w.Get("/c/outdoor");
            Report.Check(!cat.IsErrorPage && cat.Html.Contains("dir=\"rtl\""), "Category page renders in Arabic");
            var aisha = await As("aisha@rently.test");
            var portal = await aisha.Get("/customer");
            Report.Check(!portal.IsErrorPage, "Arabic-speaking customer's portal loads", portal.Outcome);
            var admin = await Admin.Get("/admin");
            Report.Check(admin.Html.Contains("lang=\"en\""), "Admin portal stays in English");
        });

        Report.Area = "Extensions";
        await Step("Owner declines an extension from the booking page", async () =>
        {
            var bid = await Db.Scalar<int?>(@"SELECT TOP 1 b.BookingId FROM dbo.Bookings b JOIN dbo.Users o ON o.UserId = b.OwnerUserId JOIN dbo.Users r ON r.UserId = b.RenterUserId
                WHERE o.EmailNormalized = N'fatima@rently.test' AND r.EmailNormalized = N'omar@rently.test' AND b.Status = N'Active Rental'
                AND NOT EXISTS (SELECT 1 FROM dbo.BookingExtensions e WHERE e.BookingId = b.BookingId AND e.Status IN (N'Pending', N'Approved'))");
            if (bid is not { } id) { Report.Info("No active rental available for the extension-decline check"); return; }
            var end = await Db.Scalar<DateTime>("SELECT EndUtc FROM dbo.Bookings WHERE BookingId = @id", new { id });
            var c = await As("omar@rently.test"); var cp = await c.Get($"/customer/bookings/{id}");
            Ok(await c.PostWithToken(cp.Token, $"/customer/bookings/{id}/extend", new[] { ("newEnd", (string?)Dt(TimeZoneInfo.ConvertTimeFromUtc(end, Dubai).AddDays(2))), ("message", "Could I keep it two more days?") }), "Renter asks for a second extension");
            var ext = await Db.Scalar<int>("SELECT TOP 1 ExtensionId FROM dbo.BookingExtensions WHERE BookingId = @id ORDER BY ExtensionId DESC", new { id });
            var w = await As("fatima@rently.test"); var bp = await w.Get($"/member/bookings/{id}");
            var res = await w.PostWithToken(bp.Token, $"/member/extensions/{ext}/decline", new[] { ("reason", (string?)"Already booked by another customer from tomorrow, sorry.") });
            Ok(res, "Owner declines the second extension with a reason");
            Report.Check(res.Path == $"/member/bookings/{id}", "After deciding on the booking page, the owner stays on that booking", res.Path);
            Report.Check(await Status(id) == "Active Rental", "Declined extension returns the rental to Active Rental", await Status(id) ?? "");
        });

        Report.Area = "Member onboarding validation";
        await Step("Become-member validation messages", async () =>
        {
            var w = await As("omar@rently.test");
            var page = await w.Get("/customer/become-member");
            if (page.Path != "/customer/become-member") { Report.Info("Omar can't open become-member", page.Path); return; }
            var res = await w.PostWithToken(page.Token, "/customer/become-member", new[] { ("DisplayName", (string?)"Om"), ("Bio", "short"), ("Iban", "AE120030000012345678901"), ("IdNumber", "784-1992-1234567-8") });
            Refused(res, "Become-member form explains each missing/invalid field");
            Report.Check((res.FormErrors ?? "").Contains("check digits"), "Wrong IBAN check digits get a specific message", res.FormErrors ?? "");
            Report.Check(res.Doc.QuerySelector("#Iban")?.GetAttribute("value") == "AE120030000012345678901" && res.Doc.QuerySelector("#IdNumber")?.GetAttribute("value") == "784-1992-1234567-8", "IBAN and ID number keep what was typed after an error");
            var sidebarActive = res.Doc.QuerySelector(".sb-link.active")?.GetAttribute("href");
            Report.Check(sidebarActive != "/customer", "Sidebar doesn't highlight 'Dashboard' on the become-member page", "active: " + (sidebarActive ?? "none"));
        });
    }
}
