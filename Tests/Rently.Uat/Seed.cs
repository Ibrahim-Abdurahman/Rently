using static Uat.S;

namespace Uat;

/// <summary>Phase 1: Rently staff set up the business, people sign up and become members, members list items, staff approve them.</summary>
public static class Seed
{
    public static async Task Run()
    {
        Report.Area = "Public website (anonymous)";
        var anon = new Web("anonymous");
        foreach (var path in new[] { "/", "/browse", "/categories", "/c/cameras", "/help", "/contact", "/become-a-member", "/p/terms", "/p/privacy", "/sitemap.xml", "/robots.txt", "/account/login", "/account/register", "/account/forgot-password" })
        {
            var p = await anon.Get(path);
            Report.Check(!p.IsErrorPage && p.Status == 200, "Open " + path, $"{p.Status} \"{p.Title}\"", path);
        }
        foreach (var path in new[] { "/customer", "/member", "/admin", "/customer/bookings" })
        {
            var p = await anon.Get(path);
            Report.Check(p.Path.Contains("login"), "Anonymous is sent to log in: " + path, p.Path, path);
        }
        await Step("Contact form", async () =>
        {
            var p = await anon.Post("/contact", "/contact", new[] { ("Name", (string?)"Mariam Yousef"), ("Email", "mariam@rently.test"), ("Mobile", "+971509998877"), ("Topic", "Partnership"), ("BookingRef", ""), ("Body", "Hello, we run a camera shop in Deira and would like to list our rental fleet on Rently. Who can we talk to?") });
            Ok(p, "Contact form submits");
            var bad = await anon.Post("/contact", "/contact", new[] { ("Name", (string?)"M"), ("Email", "not-an-email"), ("Topic", "Other"), ("Body", "short") });
            Refused(bad, "Contact form rejects invalid input");
        });

        Report.Area = "Admin setup";
        Admin = await As("admin@rently.test", staff: true);
        await AdminSetup();

        Report.Area = "Sign-up and verification";
        foreach (var c in Data.Customers) await Onboard(c, verifyId: c.Key != "james");
        foreach (var m in Data.Members) await Onboard(m.P, verifyId: true);
        await RejectAndResubmitId("james");

        Report.Area = "Become a member";
        await Step("Existing demo member has a pickup location", async () =>
        {
            var uid = await UserId("member@rently.test");
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.MemberLocations WHERE UserId = @uid AND IsDeleted = 0", new { uid }) == 0)
            {
                var w = await As("member@rently.test");
                var p = await w.Post("/member/locations", "/member/locations/save", Forms.Read(await w.Get("/member/locations"), "/member/locations/save")
                    .With(("MemberLocationId", "0"), ("Name", "Home"), ("Address", "Villa 12, Street 4, Al Barsha 2, Dubai"), ("PublicArea", "Al Barsha"), ("Emirate", "Dubai"), ("Instructions", "Ring the bell at the side gate."), ("IsDefault", "true")));
                Ok(p, "Demo member adds a pickup location", "/member/locations");
            }
            else Report.Pass("Demo member has a pickup location");
        });
        foreach (var m in Data.Members) await ApplyAndApprove(m);
        await ApplicationEdgeCases();

        Report.Area = "Listings";
        foreach (var item in Data.Items) await CreateListing(item);
        await ListingModeration();
        await RentlyInventory();

        Report.Area = "Website content (CMS)";
        await Cms();
    }

    // ---------------- Admin setup ----------------
    static async Task AdminSetup()
    {
        await Step("Rently locations", async () =>
        {
            foreach (var (code, name, addr, emirate, phone) in new[]
            {
                ("DXB-MAR", "Rently Hub Dubai Marina", "Shop 4, Marina Promenade, Dubai Marina", "Dubai", "+97145550100"),
                ("AUH-REEM", "Rently Hub Al Reem", "Ground floor, Sky Tower, Al Reem Island", "Abu Dhabi", "+97125550200"),
            })
            {
                if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.RentlyLocations WHERE Code = @code", new { code }) > 0) { Report.Info("Location exists: " + code); continue; }
                var page = await Admin.Get("/admin/locations/new");
                var f = Forms.Read(page, "/admin/locations/save").With(("LocationId", "0"), ("Code", code), ("Name", name), ("Address", addr), ("Emirate", emirate), ("Phone", phone),
                    ("Email", code.ToLowerInvariant() + "@rently.test"), ("Latitude", emirate == "Dubai" ? "25.0805" : "24.4984"), ("Longitude", emirate == "Dubai" ? "55.1403" : "54.4069"),
                    ("PickupInstructions", "Show your booking QR code at the counter. Free parking for 30 minutes."), ("Status", "Active"));
                for (var d = 0; d < 7; d++) f = f.With(($"Opens[{d}]", "09:00"), ($"Closes[{d}]", d == 5 ? "13:00" : "21:00"));
                var res = await Admin.PostWithToken(page.Token, "/admin/locations/save", f);
                Ok(res, "Create Rently location " + code);
            }
            var bad = await Admin.Post("/admin/locations/new", "/admin/locations/save", Forms.Read(await Admin.Get("/admin/locations/new"), "/admin/locations/save").With(("LocationId", "0"), ("Code", "DXB-MAR"), ("Name", "Dup"), ("Address", "x"), ("Phone", "abc")));
            Refused(bad, "Duplicate location code / invalid phone is refused");
        });

        await Step("Staff roles and accounts", async () =>
        {
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.Roles WHERE Name = N'Weekend Supervisor'") == 0)
            {
                var perms = new[] { "Dashboard.View", "Bookings.View", "Bookings.Edit", "Operations.View", "Operations.Edit", "Listings.View", "Users.View", "Reports.View" };
                var r = await Admin.Post("/admin/roles/new", "/admin/roles/save", new List<(string, string?)> { ("roleId", "0"), ("name", "Weekend Supervisor"), ("description", "Covers pickups, returns and late rentals at weekends. No access to money.") }
                    .Concat(perms.Select(p => ("perm", (string?)p))).ToList());
                Ok(r, "Create custom role 'Weekend Supervisor'");
            }
            var roles = (await Db.Rows("SELECT RoleId, Name FROM dbo.Roles")).ToDictionary(r => (string)r["Name"]!, r => (int)r["RoleId"]!);
            foreach (var (name, email, title, role, mobile) in new[]
            {
                ("Layla Operations", "ops@rently.test", "Operations Lead", "Operations Manager", "+971503330001"),
                ("Hassan Finance", "finance@rently.test", "Finance Manager", "Finance Manager", "+971503330002"),
                ("Maya Support", "support@rently.test", "Customer Support", "Support Agent", "+971503330003"),
                ("Ravi Listings", "listings@rently.test", "Marketplace Moderator", "Listing Manager", "+971503330004"),
                ("Dana Content", "content@rently.test", "Content Editor", "Content Editor", "+971503330005"),
                ("Tariq Weekend", "weekend@rently.test", "Weekend Supervisor", "Weekend Supervisor", "+971503330006"),
            })
            {
                if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.StaffAccounts WHERE EmailNormalized = @email", new { email }) > 0) { Report.Info("Staff exists: " + email); continue; }
                var page = await Admin.Get("/admin/staff/new");
                var f = Forms.Read(page, "/admin/staff/new").With(("FullName", name), ("Email", email), ("Mobile", mobile), ("JobTitle", title), ("RoleId", roles[role].ToString()));
                var res = await Admin.PostWithToken(page.Token, "/admin/staff/new", f);
                Ok(res, $"Create staff {email} ({role})");
            }
            var dup = await Admin.Post("/admin/staff/new", "/admin/staff/new", Forms.Read(await Admin.Get("/admin/staff/new"), "/admin/staff/new").With(("FullName", "Dup"), ("Email", "ops@rently.test"), ("RoleId", roles["Support Agent"].ToString())));
            Refused(dup, "Duplicate staff email is refused");

            // New staff get a random password and an invite email (no SMTP locally). Give them the demo password; Finance must change it at first login.
            var hash = BCrypt.Net.BCrypt.HashPassword(Data.Password, 12);
            await Db.Exec(@"UPDATE dbo.StaffAccounts SET PasswordHash = @hash, MustChangePassword = CASE WHEN EmailNormalized = N'finance@rently.test' THEN 1 ELSE 0 END
                            WHERE EmailNormalized LIKE N'%@rently.test' AND EmailNormalized <> N'admin@rently.test' AND PasswordChangedUtc IS NULL", new { hash });
            if (await Db.Scalar<bool>("SELECT MustChangePassword FROM dbo.StaffAccounts WHERE EmailNormalized = N'finance@rently.test'"))
            {
                var fin = new Web("finance@rently.test");
                await fin.Login("finance@rently.test", Data.Password, staff: true, report: false);
                var any = await fin.Get("/admin/payouts");
                Report.Check(any.Path.StartsWith("/admin/change-password"), "New staff member is forced to change the first password", any.Path);
                var weak = await fin.PostWithToken(any.Token, "/admin/change-password", new[] { ("currentPassword", (string?)Data.Password), ("newPassword", "short"), ("confirmPassword", "short") });
                Refused(weak, "A weak new staff password is refused");
                var ch = await fin.PostWithToken(weak.Token ?? any.Token, "/admin/change-password", new[] { ("currentPassword", (string?)Data.Password), ("newPassword", Data.StrongPassword), ("confirmPassword", Data.StrongPassword) });
                Report.Check(!ch.Path.StartsWith("/admin/change-password") && !ch.IsErrorPage, "Staff member sets a new password and reaches the admin portal", ch.Outcome, ch.Path);
            }
        });

        await Step("Category maintenance", async () =>
        {
            var cat = await Admin.Get("/admin/categories/8");
            var f = Forms.Read(cat, "/admin/categories/save");
            var desc = f.FirstOrDefault(x => x.Key == "Description").Value;
            var res = await Admin.PostWithToken(cat.Token, "/admin/categories/save", f.With(("IsFeatured", "true"), ("Description", string.IsNullOrWhiteSpace(desc) ? "Tents, coolers, camping kits and desert gear." : desc)));
            Ok(res, "Edit category 'Outdoor and Camping' (feature it)");
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.Subcategories WHERE CategoryId = 8 AND Slug = N'desert-kits'") == 0)
            {
                var sub = await Admin.Post("/admin/categories/8", "/admin/categories/8/subcategories", new[] { ("subcategoryId", (string?)"0"), ("name", "Desert kits"), ("nameAr", "معدات الصحراء"), ("slug", "desert-kits"), ("sortOrder", "9"), ("status", "Active") });
                Ok(sub, "Add subcategory 'Desert kits' with Arabic name");
            }
            var badSlug = await Admin.PostWithToken(cat.Token, "/admin/categories/save", Forms.Read(cat, "/admin/categories/save").With(("Slug", "Bad Slug!")));
            Refused(badSlug, "Invalid category slug is refused");
        });

        await Step("Promotions", async () =>
        {
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.Promotions WHERE Code = N'WINTER15'") == 0)
            {
                var page = await Admin.Get("/admin/cms/promotions/0");
                var res = await Admin.PostWithToken(page.Token, "/admin/cms/promotions/0", Forms.Read(page, "/admin/cms/promotions/0").With(("Name", "Winter camping 15% off"), ("Code", "WINTER15"), ("DiscountType", "Percent"), ("DiscountValue", "15"),
                    ("AppliesTo", "All items"), ("MinAmount", "100"), ("MinDays", "2"), ("StartDate", D(LocalNow.Date.AddDays(-1))), ("EndDate", D(LocalNow.Date.AddDays(90))), ("Status", "Active"), ("SectionText", "Use WINTER15 for 15% off rentals of 2 days or more.")));
                Ok(res, "Create promo code WINTER15");
                page = await Admin.Get("/admin/cms/promotions/0");
                res = await Admin.PostWithToken(page.Token, "/admin/cms/promotions/0", Forms.Read(page, "/admin/cms/promotions/0").With(("Name", "Rently hub launch AED 50 off"), ("Code", "HUB50"), ("DiscountType", "Amount"), ("DiscountValue", "50"),
                    ("AppliesTo", "Rently-owned items"), ("MinAmount", "200"), ("MinDays", ""), ("StartDate", D(LocalNow.Date.AddDays(-1))), ("EndDate", D(LocalNow.Date.AddDays(30))), ("Status", "Active")));
                Ok(res, "Create promo code HUB50 (Rently-owned items only)");
            }
            var bad = await Admin.Post("/admin/cms/promotions/0", "/admin/cms/promotions/0", Forms.Read(await Admin.Get("/admin/cms/promotions/0"), "/admin/cms/promotions/0").With(("Name", "Bad"), ("Code", "bad code"), ("DiscountType", "Percent"), ("DiscountValue", "150"), ("StartDate", D(LocalNow.Date)), ("EndDate", D(LocalNow.Date.AddDays(-5)))));
            Refused(bad, "Invalid promotion (lower-case code, 150%, end before start) is refused");
        });

        await Step("Settings change and history", async () =>
        {
            var page = await Admin.Get("/admin/settings/bookings");
            var f = Forms.Read(page, "/admin/settings/bookings");
            var res = await Admin.PostWithToken(page.Token, "/admin/settings/bookings", f);
            Ok(res, "Save the Bookings settings page unchanged");
            var g = await Admin.Get("/admin/settings/general");
            var gf = Forms.Read(g, "/admin/settings/general");
            var res2 = await Admin.PostWithToken(g.Token, "/admin/settings/general", gf.With(("site.supportPhone", "+971 4 555 0199")));
            if (gf.Any(x => x.Key == "site.supportPhone")) Ok(res2, "Change support phone in General settings"); else Report.Info("General settings has no site.supportPhone field", string.Join(",", gf.Select(x => x.Key).Distinct().Take(15)));
        });
    }

    // ---------------- People ----------------
    static async Task Onboard(Person p, bool verifyId)
    {
        await Step("Onboard " + p.Email, async () =>
        {
            var exists = await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.Users WHERE EmailNormalized = @e", new { e = p.Email }) > 0;
            Web w;
            if (!exists)
            {
                w = new Web(p.Email);
                var res = await w.Post("/account/register", "/account/register", new[] { ("FullName", (string?)p.Name), ("Email", p.Email), ("Mobile", p.Mobile), ("Country", "United Arab Emirates"),
                    ("Emirate", p.Emirate), ("Password", Data.StrongPassword), ("ConfirmPassword", Data.StrongPassword), ("AcceptTerms", "true"), ("Confirm18", "true") });
                if (!Ok(res, $"Register {p.Email}", "/customer")) return;
                Users[p.Email] = w;
            }
            else w = await As(p.Email);
            var uid = await UserId(p.Email);

            // Profile details
            var prof = await w.Get("/customer/profile");
            var pf = Forms.Read(prof, "/customer/profile").With(("dateOfBirth", "1991-04-12"), ("preferredLanguage", p.Key == "aisha" ? "ar" : "en"), ("emirate", p.Emirate));
            Ok(await w.PostWithToken(prof.Token, "/customer/profile", pf), $"{p.Key}: update profile");

            // ID documents
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.UserDocuments WHERE UserId = @uid AND IsDeleted = 0", new { uid }) == 0)
                foreach (var (doc, exp) in new[] { ("Emirates ID (front)", D(LocalNow.Date.AddYears(3))), ("Emirates ID (back)", D(LocalNow.Date.AddYears(3))), ("Selfie", "") })
                {
                    var v = await w.Get("/customer/verification");
                    var res = await w.PostWithToken(v.Token, "/customer/verification", new[] { ("docType", (string?)doc), ("expiry", exp) }, new[] { ("file", Data.Img($"id-{p.Key}-front.jpg")) });
                    Ok(res, $"{p.Key}: upload {doc}", "/customer/verification");
                }

            // Staff verify email and ID
            var u = await Admin.Get($"/admin/users/{uid}");
            if (await Db.Scalar<bool>("SELECT EmailVerified FROM dbo.Users WHERE UserId = @uid", new { uid }) == false)
                Ok(await Admin.PostWithToken(u.Token, $"/admin/users/{uid}/verify-email", Array.Empty<(string, string?)>()), $"Admin marks {p.Key}'s email verified");
            if (verifyId)
                foreach (var d in await Db.Rows("SELECT DocumentId FROM dbo.UserDocuments WHERE UserId = @uid AND Status = N'Under Review' AND IsDeleted = 0", new { uid }))
                {
                    var docs = await Admin.Get("/admin/users/documents?status=review");
                    Ok(await Admin.PostWithToken(docs.Token, $"/admin/users/documents/{d["DocumentId"]}/verify", new[] { ("returnUrl", (string?)"/admin/users/documents") }), $"Admin verifies {p.Key}'s document #{d["DocumentId"]}");
                }
            if (verifyId) Report.Check(await Db.Scalar<bool>("SELECT IdentityVerified FROM dbo.Users WHERE UserId = @uid", new { uid }), $"{p.Key} is ID-verified after EID front + back + selfie");
        });
    }

    static async Task RejectAndResubmitId(string key)
    {
        await Step("ID rejection and resubmission", async () =>
        {
            var email = key + "@rently.test"; var uid = await UserId(email);
            var front = await Db.Scalar<int?>("SELECT TOP 1 DocumentId FROM dbo.UserDocuments WHERE UserId = @uid AND DocType = N'Emirates ID (front)' AND Status = N'Under Review'", new { uid });
            if (front is null) { Report.Info("No pending document to reject for " + key); return; }
            var docs = await Admin.Get("/admin/users/documents?status=review");
            var r = await Admin.PostWithToken(docs.Token, $"/admin/users/documents/{front}/reject", new[] { ("reason", (string?)"The photo is blurred and the ID number can't be read. Please upload a sharper photo."), ("returnUrl", "/admin/users/documents") });
            Ok(r, "Admin rejects a blurred ID document with a reason");
            var w = await As(email);
            var v = await w.Get("/customer/verification");
            Report.Check(v.Contains("blurred"), "Customer sees the rejection reason on the verification page");
            Ok(await w.PostWithToken(v.Token, "/customer/verification", new[] { ("docType", (string?)"Emirates ID (front)"), ("expiry", D(LocalNow.Date.AddYears(2))) }, new[] { ("file", Data.Img($"id-{key}-front.jpg")) }), "Customer re-uploads the document");
            var expired = await w.PostWithToken((await w.Get("/customer/verification")).Token, "/customer/verification", new[] { ("docType", (string?)"Passport"), ("expiry", D(LocalNow.Date.AddDays(-3))) }, new[] { ("file", Data.Img($"id-{key}-front.jpg")) });
            Refused(expired, "Expired passport is refused");
            foreach (var d in await Db.Rows("SELECT DocumentId FROM dbo.UserDocuments WHERE UserId = @uid AND Status = N'Under Review' AND IsDeleted = 0", new { uid }))
                Ok(await Admin.PostWithToken((await Admin.Get("/admin/users/documents")).Token, $"/admin/users/documents/{d["DocumentId"]}/verify", new[] { ("returnUrl", (string?)"/admin/users/documents") }), $"Admin verifies {key}'s resubmitted document");
            Report.Check(await Db.Scalar<bool>("SELECT IdentityVerified FROM dbo.Users WHERE UserId = @uid", new { uid }), $"{key} is ID-verified after resubmission");
        });
    }

    static async Task ApplyAndApprove((Person P, string Shop, string Bio, string Address, string Bank, string Iban) m)
    {
        await Step("Member application " + m.P.Email, async () =>
        {
            var uid = await UserId(m.P.Email);
            if (await Db.Scalar<bool>("SELECT IsMember FROM dbo.Users WHERE UserId = @uid", new { uid })) { Report.Info(m.P.Key + " is already a member"); return; }
            var w = await As(m.P.Email);
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.MemberApplications WHERE UserId = @uid", new { uid }) == 0)
            {
                // First attempt with a mistyped IBAN: the form must keep the values and explain the problem.
                var page = await w.Get("/customer/become-member");
                var badIban = m.Iban[..^1] + (m.Iban[^1] == '0' ? '1' : '0');
                var fields = new List<(string, string?)> { ("DisplayName", m.Shop), ("Bio", m.Bio), ("PickupAddress", m.Address), ("Emirate", m.P.Emirate), ("PublicArea", m.P.Area), ("IdType", "Emirates ID"),
                    ("IdNumber", "784-1990-" + (1234560 + m.P.Key.Length) + "-1"), ("IdExpiry", D(LocalNow.Date.AddYears(3))), ("BankName", m.Bank), ("AccountHolder", m.P.Name), ("Iban", badIban), ("AcceptPolicy", "true") };
                var bad = await w.PostWithToken(page.Token, "/customer/become-member", fields);
                Refused(bad, $"{m.P.Key}: mistyped IBAN is refused", "check digits");
                Report.Check(bad.Doc.QuerySelector("#Iban")?.GetAttribute("value") == badIban, $"{m.P.Key}: IBAN field keeps the typed value after an error");
                var good = await w.PostWithToken(bad.Token, "/customer/become-member", fields.Select(f => f.Item1 == "Iban" ? ("Iban", (string?)(m.Iban[..4] + " " + m.Iban[4..8] + " " + m.Iban[8..12] + " " + m.Iban[12..16] + " " + m.Iban[16..20] + " " + m.Iban[20..])) : f).ToList());
                Ok(good, $"{m.P.Key}: submit member application (IBAN with spaces)", "/customer/become-member");
            }
            var appId = await Db.Scalar<int>("SELECT TOP 1 ApplicationId FROM dbo.MemberApplications WHERE UserId = @uid ORDER BY ApplicationId DESC", new { uid });
            var a = await Admin.Get($"/admin/members/applications/{appId}");
            Ok(await Admin.PostWithToken(a.Token, $"/admin/members/applications/{appId}/approve", Array.Empty<(string, string?)>()), $"Admin approves {m.Shop}");
            var portal = await w.Get("/member");
            Report.Check(portal.Path == "/member" && !portal.IsErrorPage, $"{m.P.Key} can open the member portal right after approval (no re-login)", portal.Outcome, portal.Path);
        });
    }

    static async Task ApplicationEdgeCases()
    {
        await Step("Application: request more info and reply", async () =>
        {
            var w = await As("aisha@rently.test"); var uid = await UserId("aisha@rently.test");
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.MemberApplications WHERE UserId = @uid", new { uid }) == 0)
            {
                var page = await w.Get("/customer/become-member");
                Ok(await w.PostWithToken(page.Token, "/customer/become-member", new[] { ("DisplayName", (string?)"Aisha's Baby Gear"), ("Bio", "Mum of three renting out strollers, car seats and travel cots for visiting families."),
                    ("PickupAddress", "Villa 3, Street 12, Al Barsha 3, Dubai"), ("Emirate", "Dubai"), ("PublicArea", "Al Barsha"), ("IdType", "Passport"), ("IdNumber", "P1234567"), ("IdExpiry", D(LocalNow.Date.AddYears(4))),
                    ("BankName", "Dubai Islamic Bank"), ("AccountHolder", "Aisha Rahman"), ("Iban", "AE070331234567890123456"), ("AcceptPolicy", "true") }), "aisha: submit member application", "/customer/become-member");
                var appId = await Db.Scalar<int>("SELECT TOP 1 ApplicationId FROM dbo.MemberApplications WHERE UserId = @uid ORDER BY ApplicationId DESC", new { uid });
                var a = await Admin.Get($"/admin/members/applications/{appId}");
                Ok(await Admin.PostWithToken(a.Token, $"/admin/members/applications/{appId}/request-info", new[] { ("reason", (string?)"Please tell us which baby items you plan to list and confirm they meet UAE safety standards.") }), "Admin requests more information");
                var bm = await w.Get("/customer/become-member");
                Report.Check(bm.Contains("safety standards"), "Applicant sees the request on the become-member page");
                Ok(await w.PostWithToken(bm.Token, "/customer/become-member/reply", new[] { ("reply", (string?)"Strollers (Bugaboo, Joie), Graco car seats and travel cots. All have EU/UAE safety labels and I can send photos.") }), "Applicant replies; application back in review", "/customer/become-member");
                Report.Info("Aisha's application is left Pending for the demo (Admin › Member applications)");
            }
            var c = await As("sara@rently.test");
            var mp = await c.Get("/member");
            Report.Check(!mp.Path.StartsWith("/member"), "A non-member customer cannot open the member portal", mp.Path);
        });
    }

    // ---------------- Listings ----------------
    internal static async Task CreateListing(Item it)
    {
        await Step("Listing " + it.Name, async () =>
        {
            if (await ListingId(it.Name) > 0) { Report.Info("Listing exists: " + it.Name); return; }
            var email = it.Owner + "@rently.test";
            var w = await As(email);
            var page = await w.Get("/member/listings/new");
            if (page.FlashError is { } fe) { Report.Fail($"{it.Owner}: open new listing form", fe, page.Path); return; }
            var sub = page.Doc.QuerySelectorAll("select[name=SubcategoryId] option").Select(o => (o.GetAttribute("value"), o.GetAttribute("data-cat") ?? o.GetAttribute("data-category"))).FirstOrDefault(o => o.Item2 == it.CategoryId.ToString()).Item1;
            var f = Forms.Read(page, "/member/listings/new").With(("Name", it.Name), ("Brand", it.Brand), ("Model", it.Model), ("CategoryId", it.CategoryId.ToString()), ("SubcategoryId", sub ?? ""), ("Condition", it.Condition), ("Description", it.Description),
                ("DailyPrice", it.Daily.ToString(Inv)), ("WeeklyPrice", it.Weekly?.ToString(Inv) ?? ""), ("MonthlyPrice", it.Monthly?.ToString(Inv) ?? ""), ("Discount3Days", "5"), ("Discount7Days", "10"), ("Discount28Days", it.Monthly is null ? "" : "20"),
                ("Deposit", it.Deposit.ToString(Inv)), ("ReplacementValue", it.Replacement.ToString(Inv)), ("MinDays", "1"), ("MaxDays", "30"), ("MinNoticeHours", "2"), ("BufferHours", "2"),
                ("PickupFrom", "08:00"), ("PickupTo", "21:00"), ("ReturnFrom", "08:00"), ("ReturnTo", "21:00"), ("InstantBooking", it.Instant ? "true" : "false"), ("CancellationPolicy", it.Policy), ("GraceMinutes", "60"), ("LateFeeHourly", "25"), ("LateFeeDailyMax", "200"),
                ("PickupInstructions", "Message me 30 minutes before you arrive."), ("ReturnInstructions", "Please return clean and with all accessories."), ("RentalTerms", "Valid Emirates ID or passport required at pickup."), ("DamageTerms", "Repair costs are deducted from the deposit."),
                ("Submit", it.Key == "macbook" ? "draft" : "submit"));
            for (var i = 0; i < 12; i++) f = f.With(($"Specs[{i}].Name", null), ($"Specs[{i}].Value", null));
            for (var i = 0; i < it.Specs.Length; i++) { var s = it.Specs[i].Split('|'); f = f.With(($"Specs[{i}].Name", s[0]), ($"Specs[{i}].Value", s[1])); }
            for (var i = 0; i < 5; i++) f = f.With(($"Charges[{i}].Name", null), ($"Charges[{i}].Amount", null), ($"Charges[{i}].Basis", null));
            for (var i = 0; i < it.Charges.Length; i++) f = f.With(($"Charges[{i}].Name", it.Charges[i].Name), ($"Charges[{i}].Amount", it.Charges[i].Amount.ToString(Inv)), ($"Charges[{i}].Basis", it.Charges[i].Basis));
            var photos = Data.Photos(it.Key).Length >= 3 ? Showcase.Upload(it.Key)
                : new[] { ("photos", Data.Img($"{it.Key}-1.jpg")), ("photos", Data.Img($"{it.Key}-2.jpg")), ("photos", Data.Img($"{it.Key}-1.jpg")) };
            if (it.Key == "ps5")
            {
                var few = await w.PostWithToken(page.Token, "/member/listings/new", f, photos.Take(1));
                Refused(few, "Submitting a listing with 1 photo is refused (minimum 3)", "photo");
            }
            var res = await w.PostWithToken(page.Token, "/member/listings/new", f, photos);
            Ok(res, $"{it.Owner}: create listing '{it.Name}' ({(it.Key == "macbook" ? "draft" : "submit for approval")})", "/member/listings/");
        });
    }

    static async Task ListingModeration()
    {
        await Step("Listing moderation", async () =>
        {
            var pending = await Db.Rows("SELECT ListingId, Name FROM dbo.Listings WHERE Status = N'Pending Approval' AND IsDeleted = 0");
            foreach (var l in pending)
            {
                var id = (int)l["ListingId"]!; var name = (string)l["Name"]!;
                var page = await Admin.Get($"/admin/listings/{id}");
                if (name.StartsWith("Electric Tile Cutter"))
                    Ok(await Admin.PostWithToken(page.Token, $"/admin/listings/{id}/reject", new[] { ("reason", (string?)"Photos don't show the blade and stand. Please add clear photos of the whole cutter.") }), "Admin rejects 'Electric Tile Cutter' with a reason");
                else if (name.StartsWith("LED Dance Floor"))
                    Report.Info("Left 'LED Dance Floor' pending approval for the demo");
                else
                    Ok(await Admin.PostWithToken(page.Token, $"/admin/listings/{id}/approve", new[] { ("returnUrl", (string?)$"/admin/listings/{id}") }), $"Admin approves '{name}'");
            }
            // Member fixes the rejected listing and resubmits
            var tile = await ListingId("Electric Tile Cutter 800mm");
            if (tile > 0 && await Db.Scalar<string>("SELECT Status FROM dbo.Listings WHERE ListingId = @tile", new { tile }) == "Rejected")
            {
                var w = await As("rahul@rently.test");
                var notif = await w.Get("/member/notifications");
                Report.Check(notif.Contains("Electric Tile Cutter"), "Member is notified that the listing needs changes");
                var edit = await w.Get($"/member/listings/{tile}/edit");
                var f = Forms.Read(edit, $"/member/listings/{tile}/edit").With(("Description", "Rubi electric wet tile cutter for tiles up to 800 mm with folding stand and water tray. Photos now show the blade, stand and tray. Blade checked before every rental."), ("Submit", "submit"));
                Ok(await w.PostWithToken(edit.Token, $"/member/listings/{tile}/edit", f, new[] { ("photos", Data.Img("tile-cutter-2.jpg")) }), "Member edits and resubmits the rejected listing", $"/member/listings/{tile}");
                var page = await Admin.Get($"/admin/listings/{tile}");
                Ok(await Admin.PostWithToken(page.Token, $"/admin/listings/{tile}/approve", Array.Empty<(string, string?)>()), "Admin approves the corrected listing");
            }
            // Member pauses one listing, then unpauses
            var ladder = await ListingId("Telescopic Aluminium Ladder 5m");
            if (ladder > 0)
            {
                var w = await As("rahul@rently.test");
                var d = await w.Get($"/member/listings/{ladder}");
                Ok(await w.PostWithToken(d.Token, $"/member/listings/{ladder}/pause", Array.Empty<(string, string?)>()), "Member pauses a listing");
                var anon = await new Web("anon2").Get($"/item/{ladder}");
                Report.Check(anon.Status == 404 || anon.IsErrorPage || anon.Contains("not available"), "Paused listing is not bookable on the public site", anon.Outcome);
                d = await w.Get($"/member/listings/{ladder}");
                Ok(await w.PostWithToken(d.Token, $"/member/listings/{ladder}/unpause", Array.Empty<(string, string?)>()), "Member makes the listing available again");
                Ok(await w.PostWithToken((await w.Get($"/member/listings/{ladder}")).Token, $"/member/listings/{ladder}/blocks", new[] { ("start", (string?)D(LocalNow.Date.AddDays(40))), ("end", D(LocalNow.Date.AddDays(42))), ("type", "Blocked"), ("reason", "Using it myself for a home project") }), "Member blocks dates on the availability calendar");
            }
            // Staff features a listing
            var sony = await ListingId("Sony A7 IV Mirrorless Kit");
            var lp = await Admin.Get($"/admin/listings/{sony}");
            Ok(await Admin.PostWithToken(lp.Token, $"/admin/listings/{sony}/feature", new[] { ("on", (string?)"true"), ("until", D(LocalNow.Date.AddDays(60))) }), "Admin features 'Sony A7 IV' on the home page");
            // Members' public view
            var pub = await new Web("anon3").Get("/browse?q=camera");
            Report.Check(pub.Contains("Sony A7 IV"), "Approved listing appears in public search", pub.Outcome);
            var draft = await new Web("anon4").Get("/browse?q=MacBook");
            Report.Check(!draft.Contains("MacBook Pro 14-inch M3"), "Draft listing does not appear in public search");
        });
    }

    internal static async Task RentlyInventory()
    {
        foreach (var i in Data.RentlyInventory)
            await Step("Inventory " + i.Name, async () =>
            {
                if (await ListingId(i.Name) > 0) { Report.Info("Inventory exists: " + i.Name); return; }
                var page = await Admin.Get("/admin/inventory/new");
                var locId = await Db.Scalar<int>("SELECT LocationId FROM dbo.RentlyLocations WHERE Code = @c", new { c = i.Loc });
                var f = Forms.Read(page, "/admin/inventory/save").With(("ListingId", "0"), ("Name", i.Name), ("CategoryId", i.Cat.ToString()), ("SubcategoryId", ""), ("Brand", "Rently"), ("Model", i.Tag), ("Description", i.Desc),
                    ("Condition", "Excellent"), ("DailyPrice", i.Daily.ToString(Inv)), ("WeeklyPrice", (i.Daily * 5.5m).ToString("0", Inv)), ("MonthlyPrice", ""), ("Deposit", i.Deposit.ToString(Inv)), ("ReplacementValue", (i.Deposit * 4).ToString(Inv)),
                    ("MinDays", "1"), ("MaxDays", "30"), ("MinNoticeHours", "2"), ("BufferHours", "2"), ("PickupFrom", "09:00"), ("PickupTo", "20:00"), ("ReturnFrom", "09:00"), ("ReturnTo", "20:00"),
                    ("RentlyLocationId", locId.ToString()), ("ReturnRentlyLocationId", ""), ("CancellationPolicy", "Moderate"), ("GraceMinutes", "60"), ("LateFeeHourly", "20"), ("LateFeeDailyMax", "150"), ("InstantBooking", "true"),
                    ("AssetTag", i.Tag), ("PurchasePrice", (i.Deposit * 3).ToString(Inv)), ("PurchaseDate", "2025-09-01"), ("Status", "Published"), ("SpecName", "Asset tag"), ("SpecValue", i.Tag),
                    ("PickupInstructions", "Collect from the Rently hub counter. Bring your Emirates ID."), ("RentalTerms", "Valid ID required. Late fees apply after the grace period."));
                var res = await Admin.PostWithToken(page.Token, "/admin/inventory/save", f, Data.Photos(i.Key).Length > 0 ? Showcase.Upload(i.Key)
                    : new[] { ("photos", Data.Img($"{i.Key}-1.jpg")), ("photos", Data.Img($"{i.Key}-2.jpg")) });
                Ok(res, $"Staff add Rently inventory '{i.Name}' at {i.Loc}", "/admin/inventory/");
            });
        await Step("Inventory maintenance", async () =>
        {
            var tm = await ListingId("Foldable Treadmill");
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.InventoryMaintenance WHERE ListingId = @tm", new { tm }) > 0) return;
            var page = await Admin.Get($"/admin/inventory/{tm}");
            var noDate = await Admin.PostWithToken(page.Token, $"/admin/inventory/{tm}/maintenance", new[] { ("issue", (string?)"Belt alignment"), ("startDate", ""), ("cost", "0") });
            Refused(noDate, "Maintenance without a start date is refused");
            Ok(await Admin.PostWithToken(page.Token, $"/admin/inventory/{tm}/maintenance", new[] { ("issue", (string?)"Belt alignment and lubrication service"), ("startDate", D(LocalNow.Date.AddDays(20))), ("expectedEnd", D(LocalNow.Date.AddDays(21))), ("cost", "180"), ("vendor", "FitServe LLC") }), "Schedule maintenance for the treadmill");
        });
    }

    // ---------------- CMS ----------------
    static async Task Cms()
    {
        await Step("Banners", async () =>
        {
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.HomepageBanners") > 0) { Report.Info("Banners exist"); return; }
            var banners = new[] { ("banner-1.jpg", "Rent it. Use it. Return it.", "Cameras, tools, camping kits and party gear from verified members across the UAE.", "/browse", "", "Hero", "استأجر. استخدم. أعد."),
                                  ("banner-2.jpg", "Desert camping season is here", "Tents, coolers and 4x4 recovery kits. Use WINTER15 for 15% off.", "/c/outdoor", "WINTER15", "Hero", "موسم التخييم في الصحراء"),
                                  ("banner-3.jpg", "Planning an event?", "Sound systems, LED dance floors and projectors in Dubai.", "/c/events", "", "Promo", "تخطط لمناسبة؟") };
            var order = 1;
            foreach (var (img, title, sub, link, promo, place, ar) in banners)
            {
                var page = await Admin.Get("/admin/cms/banners/0");
                var f = Forms.Read(page, "/admin/cms/banners/0").With(("Title", title), ("Subtitle", sub), ("TitleAr", ar), ("LinkUrl", link), ("PromoCode", promo), ("Placement", place), ("StartDate", D(LocalNow.Date.AddDays(-1))), ("EndDate", D(LocalNow.Date.AddDays(90))),
                    ("Audience", "Everyone"), ("Status", "Published"), ("SortOrder", (order++).ToString()));
                var file = File.Exists(Data.PhotoFile("banners", img)) ? Data.PhotoFile("banners", img) : Data.Img(img);
                Ok(await Admin.PostWithToken(page.Token, "/admin/cms/banners/0", f, new[] { ("Image", file) }), "Create banner: " + title, "/admin/cms/banners");
            }
            var bad = await Admin.Post("/admin/cms/banners/0", "/admin/cms/banners/0", Forms.Read(await Admin.Get("/admin/cms/banners/0"), "/admin/cms/banners/0").With(("Title", "Bad link"), ("LinkUrl", "javascript:alert(1)")));
            Report.Check(bad.FlashError is not null || bad.FormErrors is not null, "Banner with a javascript: link is refused", bad.Outcome);
        });
        await Step("Featured and FAQ", async () =>
        {
            var fp = await Admin.Get("/admin/cms/featured");
            foreach (var name in new[] { "JBL PA Sound System 2kW", "Desert Camping Kit for 4", "DJI Mini 4 Pro Drone Fly More" })
            {
                var r = await Db.Scalar<string>("SELECT PublicRef FROM dbo.Listings WHERE Name = @n AND Status = N'Published'", new { n = name });
                if (r is null) { Report.Warn("Not published, can't feature: " + name); continue; }
                if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.FeaturedListings f JOIN dbo.Listings l ON l.ListingId = f.ListingId WHERE l.PublicRef = @r", new { r }) > 0) continue;
                Ok(await Admin.PostWithToken(fp.Token, "/admin/cms/featured/listing", new[] { ("ListingRef", (string?)r), ("SortOrder", "1"), ("FeaturedUntil", D(LocalNow.Date.AddDays(45))) }), "Feature listing " + r + " on the home page");
            }
            Refused(await Admin.PostWithToken(fp.Token, "/admin/cms/featured/listing", new[] { ("ListingRef", (string?)"RN-999999"), ("SortOrder", "1") }), "Featuring a non-existent listing ref is refused");
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.Faq WHERE Question LIKE N'%drone%'") == 0)
            {
                var page = await Admin.Get("/admin/cms/faq/0");
                Ok(await Admin.PostWithToken(page.Token, "/admin/cms/faq/0", Forms.Read(page, "/admin/cms/faq/0").With(("Category", "Renting"), ("Question", "Can I fly a rented drone anywhere in the UAE?"),
                    ("Answer", "No. You must follow GCAA and local rules, register where required and never fly near airports or over crowds. The renter is responsible for fines."), ("QuestionAr", "هل يمكنني الطيران بالطائرة المسيّرة المستأجرة في أي مكان؟"),
                    ("AnswerAr", "لا. يجب الالتزام بقوانين الهيئة العامة للطيران المدني والقوانين المحلية."), ("SortOrder", "20"), ("Status", "Published"), ("ShowOnHomepage", "true"))), "Add FAQ with Arabic translation", "/admin/cms/faq");
            }
        });
        await Step("CMS page publish and version", async () =>
        {
            var pid = await Db.Scalar<int?>("SELECT PageId FROM dbo.WebsitePages WHERE Slug = N'safety-tips'");
            var page = await Admin.Get(pid is null ? "/admin/cms/pages/new" : $"/admin/cms/pages/{pid}");
            var action = pid is null ? "/admin/cms/pages/0" : $"/admin/cms/pages/{pid}";
            var f = Forms.Read(page, action).With(("Slug", "safety-tips"), ("Title", "Safety tips for renters and owners"), ("Intro", "How to hand over items safely and avoid disputes."),
                ("Body", "<h2>Before pickup</h2><p>Check the item together and take photos.</p><h2>At return</h2><p>Inspect accessories against the checklist.</p><script>alert('x')</script>"), ("Status", "Published"), ("FooterColumn", "Help"));
            var res = await Admin.PostWithToken(page.Token, action, f);
            Ok(res, "Publish CMS page 'Safety tips'");
            var pub = await new Web("anon5").Get("/p/safety-tips");
            Report.Check(pub.Status == 200 && pub.Contains("Before pickup") && !pub.Html.Contains("alert('x')"), "Published page is live and script tags were removed", pub.Outcome);
            var badSave = await Admin.PostWithToken(page.Token, "/admin/cms/pages/" + (await Db.Scalar<int>("SELECT PageId FROM dbo.WebsitePages WHERE Slug = N'terms'")), Forms.Read(await Admin.Get("/admin/cms/pages/" + (await Db.Scalar<int>("SELECT PageId FROM dbo.WebsitePages WHERE Slug = N'terms'"))), "/admin/cms/pages/" + (await Db.Scalar<int>("SELECT PageId FROM dbo.WebsitePages WHERE Slug = N'terms'"))).With(("Slug", "terms-renamed")));
            Refused(badSave, "Renaming a system page's address is refused");
            Report.Check(!badSave.Html.Contains("/delete\""), "After the error, the system page still shows no Delete button", badSave.Path);
        });
    }
}
