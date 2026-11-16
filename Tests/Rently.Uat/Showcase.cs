using static Uat.S;

namespace Uat;

/// <summary>
/// Showcase phase: replaces the generated placeholder pictures with real photos (photos/&lt;key&gt;/*.jpg, public domain / CC0)
/// through the same screens people use â€” members edit their listings, staff re-approve them, staff update Rently stock,
/// categories and banners â€” and adds the extra showcase listings. Safe to re-run: items already showing real photos are skipped.
/// </summary>
public static class Showcase
{
    const string Tag = "-photo-"; // uploaded file names contain this, so a re-run can tell which listings are done

    public static async Task Run()
    {
        Report.Area = "Showcase photos";
        Admin = await As("admin@rently.test", staff: true);

        // 1. Replace photos on existing listings (members' own edit form, then staff re-approve).
        foreach (var it in Data.Items) await ReplaceMemberPhotos(it);
        foreach (var inv in Data.RentlyInventory) await ReplaceInventoryPhotos(inv.Key, inv.Name);

        // 2. New showcase listings and Rently stock (created with real photos).
        Report.Area = "Showcase listings";
        foreach (var it in Data.Items) await Seed.CreateListing(it);
        await Seed.RentlyInventory();
        await ApprovePending();
        await Feature(new[] { "Canon RF 70-200mm f/2.8 Lens", "Outdoor Majlis Seating Set", "Celestron 8-inch Telescope", "Meta Quest 3 VR Headset 512GB" });

        // 3. Category pictures and home-page banners.
        Report.Area = "Showcase content";
        await Categories();
        await Banners();

        // 4. Fresh marketplace activity (real bookings and payments) and a spread-out booking history for the charts.
        Report.Area = "Showcase activity";
        await Activity();
        await History();
    }

    static async Task Activity()
    {
        await Step("Showcase bookings", async () =>
        {
            // Instant-book items: paid and confirmed straight away.
            var quest = await Lifecycle.BookOnce("sara@rently.test", "Meta Quest 3 VR Headset 512GB", 1, 3, "S1 Sara books the Meta Quest 3");
            var sw = await Lifecycle.BookOnce("customer@rently.test", "Nintendo Switch OLED with 4 Games", 1, 4, "S2 Customer books the Nintendo Switch");
            await Lifecycle.BookOnce("priya@rently.test", "Canon RF 70-200mm f/2.8 Lens", 3, 2, "S3 Priya books the 70-200 lens");
            await Lifecycle.BookOnce("omar@rently.test", "Two-Person Sit-on-Top Kayak", 5, 2, "S4 Omar books the kayak");
            await Lifecycle.BookOnce("omar@rently.test", "DJI RS 3 Camera Gimbal", 4, 3, "S5 Omar books the gimbal");
            await Lifecycle.BookOnce("sara@rently.test", "Trek Marlin 7 Mountain Bike", 7, 2, "S6 Sara books the mountain bike", hour: 9);
            await Lifecycle.BookOnce("priya@rently.test", "Chocolate Fountain 5-Tier", 10, 1, "S7 Priya books the chocolate fountain", charges: true);
            await Lifecycle.BookOnce("aisha@rently.test", "Home Office Desk and Chair Set", 2, 7, "S8 Aisha rents a home office set from Rently");
            await Lifecycle.BookOnce("james@rently.test", "Electric Scooter", 3, 2, "S9 James rents an e-scooter from Rently");
            await Lifecycle.BookOnce("aisha@rently.test", "Yamaha FG800 Acoustic Guitar", 6, 5, "S10 Aisha books the guitar");
            // Request-to-book items: the owner decides.
            var majlis = await Lifecycle.BookOnce("aisha@rently.test", "Outdoor Majlis Seating Set", 12, 1, "S11 Aisha requests the majlis set", charges: true);
            var gen = await Lifecycle.BookOnce("customer@rently.test", "Honda 3kW Portable Generator", 8, 2, "S12 Customer requests the generator");
            await Lifecycle.BookOnce("james@rently.test", "Celestron 8-inch Telescope", 9, 2, "S13 James requests the telescope (left for the owner to decide)");
            await Lifecycle.BookOnce("sara@rently.test", "Pioneer DJ DDJ-FLX6 Controller", 12, 1, "S14 Sara requests the DJ controller (left for the owner to decide)");
            if (majlis > 0 && await Status(majlis) == "Pending Owner Approval") await Lifecycle.MemberAction("fatima@rently.test", majlis, "approve", Array.Empty<(string, string?)>(), "S11 Fatima approves the majlis request");
            if (gen > 0 && await Status(gen) == "Pending Owner Approval") await Lifecycle.MemberAction("rahul@rently.test", gen, "approve", Array.Empty<(string, string?)>(), "S12 Rahul approves the generator request");
            // Two rentals in progress right now (handover confirmed by both sides).
            if (quest > 0) await Lifecycle.StartRental(quest, "sara@rently.test", "member@rently.test", "S1");
            if (sw > 0) await Lifecycle.StartRental(sw, "customer@rently.test", "member@rently.test", "S2");
        });
    }

    /// <summary>
    /// DEMO DATA ONLY. All bookings were created by the UAT run on one day, so the dashboard charts showed a single spike.
    /// This moves the booking-time records (creation, payment, confirmation, cancellation, refund, commission) of bookings
    /// that haven't started yet back by 2â€“22 days, keeping their order. Rental dates are not changed. The append-only
    /// triggers on the ledgers are switched off inside the transaction and back on before it commits.
    /// </summary>
    static async Task History()
    {
        await Step("Spread demo booking history", async () =>
        {
            var today = TimeZoneInfo.ConvertTimeToUtc(LocalNow.Date, Dubai);
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.BookingStatusHistory WHERE CreatedUtc < DATEADD(DAY, -9, @today)", new { today }) > 0) { Report.Info("Booking history already spread"); return; }
            var ids = await Db.Rows(@"SELECT BookingId FROM dbo.Bookings WHERE CreatedUtc < @today AND CreatedUtc > DATEADD(DAY, -8, @today) AND CollectedUtc IS NULL
                                      AND Status IN (N'Confirmed', N'Ready for Pickup', N'Pending Owner Approval', N'Refunded', N'Expired', N'Cancelled', N'Rejected')", new { today });
            if (ids.Count == 0) { Report.Info("Booking history already spread"); return; }
            var skip = new[] { "StartUtc", "EndUtc", "ExpiresUtc", "OwnerResponseDueUtc", "DecisionDueUtc", "AvailableFromUtc", "ReleaseDueUtc", "ReleasedUtc", "EditableUntilUtc", "OldEndUtc", "RequestedEndUtc", "CollectedUtc", "ReturnedUtc" };
            var cols = await Db.Rows(@"SELECT t.name AS T, c.name AS C FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id
                                       WHERE c.system_type_id IN (42, 61) AND c.name LIKE N'%Utc' AND EXISTS (SELECT 1 FROM sys.columns k WHERE k.object_id = t.object_id AND k.name = N'BookingId')");
            var sql = new System.Text.StringBuilder("SET XACT_ABORT ON; BEGIN TRAN; DISABLE TRIGGER dbo.TR_CommissionTx_AppendOnly ON dbo.CommissionTransactions; DISABLE TRIGGER dbo.TR_DepositTx_AppendOnly ON dbo.DepositTransactions; DISABLE TRIGGER dbo.TR_BookingHistory_AppendOnly ON dbo.BookingStatusHistory;\n");
            foreach (var r in ids)
            {
                var id = (int)r["BookingId"]!;
                var minutes = -(((id * 7) % 21) + 2) * 1440 - (id * 37) % 600; // 2â€“22 days and a few hours back, stable per booking
                foreach (var g in cols.GroupBy(c => (string)c["T"]!))
                {
                    var set = g.Select(c => (string)c["C"]!).Where(c => !skip.Contains(c)).Select(c => $"[{c}] = DATEADD(MINUTE, {minutes}, [{c}])").ToList();
                    if (set.Count > 0) sql.Append($"UPDATE dbo.[{g.Key}] SET {string.Join(", ", set)} WHERE BookingId = {id};\n");
                }
            }
            sql.Append("ENABLE TRIGGER dbo.TR_CommissionTx_AppendOnly ON dbo.CommissionTransactions; ENABLE TRIGGER dbo.TR_DepositTx_AppendOnly ON dbo.DepositTransactions; ENABLE TRIGGER dbo.TR_BookingHistory_AppendOnly ON dbo.BookingStatusHistory; COMMIT;");
            await Db.Exec(sql.ToString());
            Report.Pass($"Spread the booking-time history of {ids.Count} not-yet-started demo bookings over the last 3 weeks (demo data only)");
        });
    }

    static async Task<bool> Done(int listingId) =>
        await Db.Scalar<int>(@"SELECT COUNT(1) FROM dbo.ListingImages i JOIN dbo.StoredFiles f ON f.FileId = i.FileId
                               WHERE i.ListingId = @listingId AND f.OriginalName LIKE N'%-photo-%'", new { listingId }) > 0;

    /// <summary>Copies photos to names like "sony-a7iv-photo-1.jpg" (what the member's browser would upload).</summary>
    internal static (string, string)[] Upload(string key, string field = "photos")
    {
        var dir = Path.Combine(Path.GetTempPath(), "rently-uat-photos");
        Directory.CreateDirectory(dir);
        return Data.Photos(key).Select((p, i) =>
        {
            var dest = Path.Combine(dir, $"{key}{Tag}{i + 1}.jpg");
            File.Copy(p, dest, true);
            return (field, dest);
        }).ToArray();
    }

    static async Task ReplaceMemberPhotos(Item it)
    {
        await Step("Photos " + it.Name, async () =>
        {
            var id = await ListingId(it.Name);
            if (id == 0) return; // created later in this phase with real photos
            if (await Done(id)) { Report.Info("Already has real photos: " + it.Name); return; }
            var files = Upload(it.Key);
            if (files.Length < 3) { Report.Warn($"No photos downloaded for {it.Key} (need 3+ in photos/{it.Key})"); return; }
            var status = await Db.Scalar<string>("SELECT Status FROM dbo.Listings WHERE ListingId = @id", new { id });
            var w = await As(it.Owner + "@rently.test");
            var edit = await w.Get($"/member/listings/{id}/edit");
            var old = edit.Doc.QuerySelectorAll("input[name=DeleteImages]").Select(e => e.GetAttribute("value")!).ToArray();
            var f = Forms.Read(edit, $"/member/listings/{id}/edit").With(("DeleteImages", old), ("Submit", status == "Draft" ? "draft" : "submit"));
            foreach (var k in f.Where(x => x.Key.StartsWith("ImageOrder[")).Select(x => x.Key).ToList()) f = f.With((k, null));
            var res = await w.PostWithToken(edit.Token, $"/member/listings/{id}/edit", f, files);
            Ok(res, $"{it.Owner}: replace photos on '{it.Name}' ({old.Length} old â†’ {files.Length} new)", $"/member/listings/{id}");
        });
    }

    static async Task ReplaceInventoryPhotos(string key, string name)
    {
        await Step("Photos " + name, async () =>
        {
            var id = await ListingId(name);
            if (id == 0) return;
            if (await Done(id)) { Report.Info("Already has real photos: " + name); return; }
            var files = Upload(key);
            if (files.Length == 0) { Report.Warn($"No photos downloaded for {key}"); return; }
            var old = await Db.Rows("SELECT ImageId FROM dbo.ListingImages WHERE ListingId = @id", new { id });
            var edit = await Admin.Get($"/admin/inventory/{id}/edit");
            var res = await Admin.PostWithToken(edit.Token, "/admin/inventory/save", Forms.Read(edit, "/admin/inventory/save"), files);
            if (!Ok(res, $"Staff upload new photos for Rently item '{name}'", $"/admin/inventory/{id}")) return;
            foreach (var o in old)
            {
                var page = await Admin.Get($"/admin/inventory/{id}/edit");
                Ok(await Admin.PostWithToken(page.Token, $"/admin/inventory/{id}/photos/{o["ImageId"]}/delete", Array.Empty<(string, string?)>()), $"Staff remove an old placeholder photo from '{name}'");
            }
        });
    }

    static async Task ApprovePending()
    {
        await Step("Approve listings after photo changes", async () =>
        {
            foreach (var l in await Db.Rows("SELECT ListingId, Name FROM dbo.Listings WHERE Status = N'Pending Approval' AND IsDeleted = 0"))
            {
                var id = (int)l["ListingId"]!; var name = (string)l["Name"]!;
                if (name.StartsWith("LED Dance Floor")) { Report.Info("Left 'LED Dance Floor' pending approval for the demo"); continue; }
                var page = await Admin.Get($"/admin/listings/{id}");
                Ok(await Admin.PostWithToken(page.Token, $"/admin/listings/{id}/approve", new[] { ("returnUrl", (string?)$"/admin/listings/{id}") }), $"Admin approves '{name}'");
            }
        });
    }

    static async Task Feature(string[] names)
    {
        await Step("Feature showcase listings", async () =>
        {
            foreach (var name in names)
            {
                var r = await Db.Scalar<string>("SELECT PublicRef FROM dbo.Listings WHERE Name = @n AND Status = N'Published' AND IsDeleted = 0", new { n = name });
                if (r is null) { Report.Warn("Not published, can't feature: " + name); continue; }
                if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.FeaturedListings f JOIN dbo.Listings l ON l.ListingId = f.ListingId WHERE l.PublicRef = @r", new { r }) > 0) continue;
                var fp = await Admin.Get("/admin/cms/featured");
                Ok(await Admin.PostWithToken(fp.Token, "/admin/cms/featured/listing", new[] { ("ListingRef", (string?)r), ("SortOrder", "2"), ("FeaturedUntil", D(LocalNow.Date.AddDays(60))) }), "Feature " + name + " on the home page");
            }
        });
    }

    static async Task Categories()
    {
        foreach (var c in await Db.Rows("SELECT CategoryId, Slug, Name, ImageFileId FROM dbo.Categories WHERE IsDeleted = 0"))
            await Step("Category photo " + c["Slug"], async () =>
            {
                var file = Data.PhotoFile("categories", c["Slug"] + ".jpg");
                if (!File.Exists(file)) return; // categories keep their designed icons unless a photo is supplied
                if (c["ImageFileId"] is Guid g && await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.StoredFiles WHERE FileId = @g AND OriginalName LIKE N'category-%'", new { g }) > 0) { Report.Info("Category already has a photo: " + c["Slug"]); return; }
                var dest = Path.Combine(Path.GetTempPath(), "rently-uat-photos", $"category-{c["Slug"]}.jpg");
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!); File.Copy(file, dest, true);
                var page = await Admin.Get($"/admin/categories/{c["CategoryId"]}");
                Ok(await Admin.PostWithToken(page.Token, "/admin/categories/save", Forms.Read(page, "/admin/categories/save"), new[] { ("image", dest) }), $"Staff upload a photo for category '{c["Name"]}'");
            });
    }

    static async Task Banners()
    {
        await Step("Fourth banner", async () =>
        {
            var file = Data.PhotoFile("banners", "banner-4.jpg");
            if (!File.Exists(file) || await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.HomepageBanners WHERE Title = N'Weekend DIY project?' AND IsDeleted = 0") > 0) return;
            var dest = Path.Combine(Path.GetTempPath(), "rently-uat-photos", "banner-photo-banner-4.jpg");
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!); File.Copy(file, dest, true);
            var page = await Admin.Get("/admin/cms/banners/0");
            var f = Forms.Read(page, "/admin/cms/banners/0").With(("Title", "Weekend DIY project?"), ("Subtitle", "Pro drills, pressure washers, ladders and generators from local members. Use HUB50 at our hubs."),
                ("TitleAr", "مشروع منزلي في عطلة نهاية الأسبوع؟"), ("LinkUrl", "/c/tools"), ("PromoCode", "HUB50"), ("Placement", "Promo"), ("StartDate", D(LocalNow.Date.AddDays(-1))), ("EndDate", D(LocalNow.Date.AddDays(90))),
                ("Audience", "Everyone"), ("Status", "Published"), ("SortOrder", "4"));
            Ok(await Admin.PostWithToken(page.Token, "/admin/cms/banners/0", f, new[] { ("Image", dest) }), "Create banner: Weekend DIY project?", "/admin/cms/banners");
        });
        var map = new Dictionary<string, string> { ["Rent it. Use it. Return it."] = "banner-1.jpg", ["Desert camping season is here"] = "banner-2.jpg", ["Planning an event?"] = "banner-3.jpg" };
        foreach (var b in await Db.Rows("SELECT BannerId, Title, FileId FROM dbo.HomepageBanners WHERE IsDeleted = 0"))
            await Step("Banner photo " + b["Title"], async () =>
            {
                if (!map.TryGetValue((string)b["Title"]!, out var name)) return;
                var file = Data.PhotoFile("banners", name);
                if (!File.Exists(file)) { Report.Warn("No banner photo " + name); return; }
                if (b["FileId"] is Guid g && await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.StoredFiles WHERE FileId = @g AND OriginalName LIKE N'banner-photo-%'", new { g }) > 0) { Report.Info("Banner already has a photo"); return; }
                var dest = Path.Combine(Path.GetTempPath(), "rently-uat-photos", "banner-photo-" + name);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!); File.Copy(file, dest, true);
                var action = $"/admin/cms/banners/{b["BannerId"]}";
                var page = await Admin.Get(action);
                Ok(await Admin.PostWithToken(page.Token, action, Forms.Read(page, action), new[] { ("Image", dest) }), $"Staff replace the banner image for '{b["Title"]}'");
            });
    }
}

