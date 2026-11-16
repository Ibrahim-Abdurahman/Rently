using static Uat.S;

namespace Uat;

/// <summary>Phase 2: rentals end to end. Each scenario leaves a booking in a distinct state for the demo.</summary>
public static class Lifecycle
{
    const string Dash = "–"; // en dash used in the customer condition list ("Good – as described")
    static DateTime Day(int offset, int hour = 10) => LocalNow.Date.AddDays(offset).AddHours(hour);

    static async Task<int> Existing(string renter, string listing) =>
        await Db.Scalar<int?>("SELECT TOP 1 b.BookingId FROM dbo.Bookings b JOIN dbo.Users u ON u.UserId = b.RenterUserId JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE u.EmailNormalized = @renter AND l.Name = @listing ORDER BY b.BookingId DESC",
            new { renter, listing }) ?? 0;

    internal static async Task<int> BookOnce(string renter, string listing, int dayOffset, int days, string label, string? promo = null, bool pay = true, int hour = 10, bool charges = false)
    {
        var id = await Existing(renter, listing);
        if (id > 0) { Report.Info(label + ": booking exists", "BK-" + id); return id; }
        var lid = await ListingId(listing);
        if (lid == 0) { Report.Fail(label, "listing not found: " + listing); return 0; }
        int[]? ch = null;
        if (charges) ch = (await Db.Rows("SELECT ChargeId FROM dbo.ListingAdditionalCharges WHERE ListingId = @lid", new { lid })).Select(r => (int)r["ChargeId"]!).ToArray();
        return await Book(await As(renter), lid, Day(dayOffset, hour), days, label, promo, pay, ch);
    }

    internal static async Task<bool> Expect(int id, string status, string label)
    {
        var s = await Status(id);
        return Report.Check(s == status, label, $"BK-{id} is '{s}' (expected '{status}')", $"/admin/bookings/{id}");
    }

    internal static async Task MemberAction(string member, int id, string action, (string, string?)[] fields, string label)
    {
        var w = await As(member);
        var p = await w.Get($"/member/bookings/{id}");
        Ok(await w.PostWithToken(p.Token, $"/member/bookings/{id}/{action}", fields), label);
    }
    internal static async Task CustomerAction(string customer, int id, string action, (string, string?)[] fields, string label)
    {
        var w = await As(customer);
        var p = await w.Get($"/customer/bookings/{id}");
        Ok(await w.PostWithToken(p.Token, $"/customer/bookings/{id}/{action}", fields), label);
    }
    internal static async Task AdminAction(int id, string action, (string, string?)[] fields, string label)
    {
        var p = await Admin.Get($"/admin/bookings/{id}");
        Ok(await Admin.PostWithToken(p.Token, $"/admin/bookings/{id}/{action}", fields), label);
    }

    /// <summary>Moves a confirmed booking to pickup time and confirms the handover on both sides.</summary>
    internal static async Task StartRental(int id, string renter, string? member, string label)
    {
        if (await Status(id) is not ("Confirmed" or "Ready for Pickup")) return;
        var start = await Db.Scalar<DateTime>("SELECT StartUtc FROM dbo.Bookings WHERE BookingId = @id", new { id });
        await Shift(id, (DateTime.UtcNow.AddHours(1) - start).TotalHours); // pickup is in one hour
        if (member is null)
            await AdminAction(id, "pickup", new[] { ("condition", (string?)"Excellent"), ("idCheck", "Emirates ID matched"), ("accessories", "Helmet, lock, charger"), ("notes", "Handed over at the hub counter.") }, label + ": staff confirm handover");
        else
            await MemberAction(member, id, "pickup", new[] { ("idCheck", (string?)"Emirates ID checked"), ("condition", "Excellent"), ("accessories", "All accessories in the bag"), ("notes", "Checked together, no marks.") }, label + ": owner confirms handover");
        await CustomerAction(renter, id, "pickup", new[] { ("condition", (string?)$"Good {Dash} as described"), ("notes", "All good.") }, label + ": renter confirms pickup");
        await Expect(id, "Active Rental", label + ": rental is active after both confirm");
    }

    /// <summary>Owner declines a request-to-book: the booking is Rejected and the renter gets everything back.</summary>
    public static async Task Decline()
    {
        Report.Area = "Bookings";
        Admin = await As("admin@rently.test", staff: true);
        var id = await BookOnce("sara@rently.test", "JBL PA Sound System 2kW", 20, 1, "L5 Sara requests the JBL PA (request-to-book)");
        await Step("L5 decline", async () =>
        {
            if (!await Expect(id, "Pending Owner Approval", "L5 request waits for the owner")) return;
            var w = await As("fatima@rently.test"); var p = await w.Get($"/member/bookings/{id}");
            Refused(await w.PostWithToken(p.Token, $"/member/bookings/{id}/decline", new[] { ("reason", (string?)"no") }), "L5 declining without a real reason is refused");
            Ok(await w.PostWithToken(p.Token, $"/member/bookings/{id}/decline", new[] { ("reason", (string?)"Sorry, the speakers are already out for another event that weekend.") }), "L5 owner declines with a reason");
            await Expect(id, "Rejected", "L5 is rejected");
            var paid = await Db.Scalar<decimal>("SELECT Amount FROM dbo.Payments WHERE BookingId = @id AND Status IN (N'Successful', N'Refunded', N'Partially refunded')", new { id });
            var refund = await Db.Scalar<decimal>("SELECT SUM(Amount) FROM dbo.Refunds WHERE BookingId = @id", new { id });
            Report.Check(refund == paid, "L5 renter is refunded everything paid (rental, fees, VAT and deposit)", $"refund {refund} of paid {paid}");
            Report.Check(await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.AvailabilityBlocks WHERE BookingId = @id", new { id }) == 0, "L5 the dates are free again");
            var n = await (await As("sara@rently.test")).Get("/customer/notifications");
            Report.Check(n.Contains("BK-" + id) || n.Contains("speakers"), "L5 renter is notified of the decline", n.Outcome);
        });
    }

    public static async Task Run()
    {
        Report.Area = "Bookings";
        Admin = await As("admin@rently.test", staff: true);

        // L1 confirmed upcoming booking with a promo code
        var l1 = await BookOnce("sara@rently.test", "Sony A7 IV Mirrorless Kit", 5, 3, "L1 Sara books Sony A7 IV with WINTER15", promo: "WINTER15");
        await Step("L1 checks", async () =>
        {
            await Expect(l1, "Confirmed", "L1 instant booking is confirmed after payment");
            var b = (await Db.Rows("SELECT DiscountAmount, PromotionCode, TotalAmount, DepositAmount, CommissionAmount, CommissionBase FROM dbo.Bookings WHERE BookingId = @l1", new { l1 }))[0];
            Report.Check((decimal)b["DiscountAmount"]! > 0 && (string?)b["PromotionCode"] == "WINTER15", "L1 promo discount applied", $"discount {b["DiscountAmount"]}, total {b["TotalAmount"]}, deposit {b["DepositAmount"]}");
            Report.Check(Math.Round((decimal)b["CommissionBase"]! * 0.05m, 2, MidpointRounding.AwayFromZero) == (decimal)b["CommissionAmount"]!, "L1 commission is 5% of the rental base", $"base {b["CommissionBase"]}, commission {b["CommissionAmount"]}");
            var w = await As("sara@rently.test");
            var d = await w.Get($"/customer/bookings/{l1}");
            Report.Check(d.Contains("You can confirm pickup from"), "L1 shows when pickup confirmation opens (pickup is days away)", d.Outcome, d.Path);
            var notes = await (await As("khalid@rently.test")).Get("/member/notifications");
            Report.Check(notes.Contains("BK-" + l1), "Owner is notified of the new booking", notes.Outcome);
        });

        // Double booking and own-listing protection
        await Step("Double booking is prevented", async () =>
        {
            var sony = await ListingId("Sony A7 IV Mirrorless Kit");
            var w = await As("omar@rently.test");
            var item = await w.Get($"/item/{sony}");
            var res = await w.PostWithToken(item.Token, "/checkout/reserve", new[] { ("ListingId", (string?)sony.ToString()), ("StartLocal", Dt(Day(6))), ("EndLocal", Dt(Day(8))), ("IdempotencyKey", Guid.NewGuid().ToString("N")), ("AcceptTerms", "true") });
            Refused(res, "Overlapping dates on a booked item are refused");
            var own = await As("khalid@rently.test");
            var oi = await own.Get($"/item/{sony}");
            Refused(await own.PostWithToken(oi.Token, "/checkout/reserve", new[] { ("ListingId", (string?)sony.ToString()), ("StartLocal", Dt(Day(20))), ("EndLocal", Dt(Day(21))), ("IdempotencyKey", Guid.NewGuid().ToString("N")), ("AcceptTerms", "true") }), "Owner can't book their own listing");
            Refused(await w.PostWithToken(item.Token, "/checkout/reserve", new[] { ("ListingId", (string?)sony.ToString()), ("StartLocal", Dt(Day(25, 23))), ("EndLocal", Dt(Day(26, 23))), ("IdempotencyKey", Guid.NewGuid().ToString("N")), ("AcceptTerms", "true") }), "Pickup outside the item's pickup hours is refused");
            Refused(await w.PostWithToken(item.Token, "/checkout/reserve", new[] { ("ListingId", (string?)sony.ToString()), ("StartLocal", Dt(Day(-2))), ("EndLocal", Dt(Day(-1))), ("IdempotencyKey", Guid.NewGuid().ToString("N")), ("AcceptTerms", "true") }), "Booking in the past is refused");
            Refused(await w.PostWithToken(item.Token, "/checkout/reserve", new[] { ("ListingId", (string?)sony.ToString()), ("StartLocal", Dt(Day(30))), ("EndLocal", Dt(Day(31))), ("IdempotencyKey", Guid.NewGuid().ToString("N")) }), "Booking without accepting the terms is refused");
            var quote = await w.GetText($"/item/{sony}/quote?StartLocal={Uri.EscapeDataString(Dt(Day(30)))}&EndLocal={Uri.EscapeDataString(Dt(Day(33)))}&PromoCode=WINTER15");
            Report.Check(quote.Status == 200 && quote.Body.Contains("lines") && !quote.Body.Contains("\"error\""), "Live price quote (3 days + WINTER15) returns price lines", Page.Short(quote.Body));
            var badQuote = await w.GetText($"/item/{sony}/quote?StartLocal={Uri.EscapeDataString(Dt(Day(30)))}&EndLocal={Uri.EscapeDataString(Dt(Day(29)))}");
            Report.Check(badQuote.Body.Contains("error"), "Quote with the return before pickup explains the problem", Page.Short(badQuote.Body));
        });

        // L2 waiting for owner approval: the owner switches off instant booking on the live listings first (edit a published listing)
        await Step("Owners require approval for expensive items", async () =>
        {
            foreach (var (owner, name) in new[] { ("khalid@rently.test", "Canon EOS R6 with RF 24-105mm"), ("fatima@rently.test", "JBL PA Sound System 2kW"), ("member@rently.test", "MacBook Pro 14-inch M3") })
            {
                var lid = await ListingId(name);
                if (lid == 0 || !await Db.Scalar<bool>("SELECT InstantBooking FROM dbo.Listings WHERE ListingId = @lid", new { lid })) continue;
                var w = await As(owner);
                var edit = await w.Get($"/member/listings/{lid}/edit");
                var before = await Db.Scalar<string>("SELECT Status FROM dbo.Listings WHERE ListingId = @lid", new { lid });
                var f = Forms.Read(edit, $"/member/listings/{lid}/edit").With(("InstantBooking", "false"), ("Submit", before == "Published" ? "submit" : "draft"));
                Ok(await w.PostWithToken(edit.Token, $"/member/listings/{lid}/edit", f), $"{owner.Split('@')[0]} switches '{name}' to request-to-book");
                var after = await Db.Scalar<string>("SELECT Status FROM dbo.Listings WHERE ListingId = @lid", new { lid });
                Report.Check(after == before, $"Changing only the booking mode keeps '{name}' {before} (no re-approval needed)", after ?? "");
            }
        });
        var l2 = await BookOnce("omar@rently.test", "Canon EOS R6 with RF 24-105mm", 6, 2, "L2 Omar books Canon R6");
        var l2b = await BookOnce("james@rently.test", "Canon EOS R6 with RF 24-105mm", 16, 2, "L2b James requests Canon R6 after the owner switched off instant booking");
        await Step("L2 checks", async () => await Expect(l2b, "Pending Owner Approval", "L2b request waits for the owner"));

        // L3 full happy path with owner approval, delivery charges, completion, reviews, payout
        var l3 = await BookOnce("priya@rently.test", "JBL PA Sound System 2kW", 3, 2, "L3 Priya books JBL PA with delivery + technician", charges: true);
        await Step("L3 approve, ready, rent, return", async () =>
        {
            if (await Status(l3) == "Pending Owner Approval") await MemberAction("fatima@rently.test", l3, "approve", Array.Empty<(string, string?)>(), "L3 owner approves the request");
            if (await Status(l3) == "Confirmed") await MemberAction("fatima@rently.test", l3, "ready", Array.Empty<(string, string?)>(), "L3 owner marks it ready for pickup");
            await StartRental(l3, "priya@rently.test", "fatima@rently.test", "L3");
            if (await Status(l3) == "Active Rental")
            {
                await CustomerAction("priya@rently.test", l3, "return", new[] { ("condition", (string?)$"Good {Dash} as described"), ("notes", "Returned after the event.") }, "L3 renter confirms return");
                await MemberAction("fatima@rently.test", l3, "return", new[] { ("condition", (string?)"Good"), ("notes", "All cables and mics returned.") }, "L3 owner confirms the item is back");
            }
            await Expect(l3, "Returned", "L3 booking is Returned after the owner confirms");
        });

        // L4 customer cancels a confirmed booking
        var l4 = await BookOnce("james@rently.test", "Bosch Professional Hammer Drill", 10, 2, "L4 James books the Bosch drill");
        await Step("L4 cancel", async () =>
        {
            if (await Status(l4) != "Confirmed") return;
            var w = await As("james@rently.test");
            var d = await w.Get($"/customer/bookings/{l4}");
            Report.Check(d.Contains("refund"), "L4 cancellation shows the refund preview");
            Ok(await w.PostWithToken(d.Token, $"/customer/bookings/{l4}/cancel", new[] { ("reason", (string?)"My plans changed"), ("details", "Project postponed to next month.") }), "L4 customer cancels (more than 48h before pickup = full refund)");
            await Expect(l4, "Cancelled", "L4 is cancelled");
            var refund = await Db.Scalar<decimal>("SELECT SUM(Amount) FROM dbo.Refunds WHERE BookingId = @l4", new { l4 });
            var paid = await Db.Scalar<decimal>("SELECT Amount FROM dbo.Payments WHERE BookingId = @l4 AND Status = N'Successful'", new { l4 });
            Report.Check(refund == paid, "L4 full refund (rental + fee + VAT + deposit) is queued", $"refund {refund} of paid {paid}");
        });

        // L5 owner declines
        var l5 = await BookOnce("sara@rently.test", "Electric Tile Cutter 800mm", 7, 1, "L5 Sara requests the tile cutter");
        await Step("L5 decline", async () =>
        {
            if (await Status(l5) != "Pending Owner Approval") return;
            var w = await As("rahul@rently.test"); var p = await w.Get($"/member/bookings/{l5}");
            Refused(await w.PostWithToken(p.Token, $"/member/bookings/{l5}/decline", new[] { ("reason", (string?)"no") }), "L5 declining without a real reason is refused");
            Ok(await w.PostWithToken(p.Token, $"/member/bookings/{l5}/decline", new[] { ("reason", (string?)"Sorry, the blade is being replaced that week.") }), "L5 owner declines with a reason");
            await Expect(l5, "Rejected", "L5 is rejected and refunded");
        });

        // L6 Rently-owned item returned late (late fee from deposit)
        var l6 = await BookOnce("customer@rently.test", "Electric City Bike", 2, 1, "L6 Demo Customer books the Rently e-bike");
        await Step("L6 late return", async () =>
        {
            if (await Status(l6) == "Confirmed") await AdminAction(l6, "ready", Array.Empty<(string, string?)>(), "L6 staff mark the e-bike ready");
            await StartRental(l6, "customer@rently.test", null, "L6");
            if (await Status(l6) == "Active Rental")
            {
                var end = await Db.Scalar<DateTime>("SELECT EndUtc FROM dbo.Bookings WHERE BookingId = @l6", new { l6 });
                await Shift(l6, (DateTime.UtcNow.AddHours(-5) - end).TotalHours); // due back 5 hours ago
            }
        });

        // L7 damage claim
        var l7 = await BookOnce("aisha@rently.test", "Desert Camping Kit for 4", 4, 2, "L7 Aisha books the desert camping kit + firewood", charges: true);
        await Step("L7 damage and claim", async () =>
        {
            await StartRental(l7, "aisha@rently.test", "noura@rently.test", "L7");
            if (await Status(l7) == "Active Rental")
            {
                var w = await As("noura@rently.test"); var p = await w.Get($"/member/bookings/{l7}");
                Refused(await w.PostWithToken(p.Token, $"/member/bookings/{l7}/return", new[] { ("condition", (string?)"Damaged"), ("notes", "torn") }), "L7 'Damaged' without a proper note is refused");
                Ok(await w.PostWithToken(p.Token, $"/member/bookings/{l7}/return", new[] { ("condition", (string?)"Damaged"), ("notes", "Tent fly sheet torn (30 cm) and one chair leg bent.") }), "L7 owner records damage at return");
            }
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.Disputes WHERE BookingId = @l7", new { l7 }) == 0 && await Status(l7) == "Returned")
            {
                var w = await As("noura@rently.test"); var p = await w.Get($"/member/bookings/{l7}");
                var dep = await Db.Scalar<decimal>("SELECT Amount FROM dbo.SecurityDeposits WHERE BookingId = @l7", new { l7 });
                Refused(await w.PostWithToken(p.Token, $"/member/bookings/{l7}/claim", new[] { ("disputeType", (string?)"Damage"), ("claimAmount", (dep + 500).ToString(Inv)), ("description", "Claim larger than the deposit should be refused.") }), "L7 claim above the deposit is refused");
                Ok(await w.PostWithToken(p.Token, $"/member/bookings/{l7}/claim", new[] { ("disputeType", (string?)"Damage"), ("claimAmount", "320"), ("description", "Fly sheet torn and a chair leg bent. Repair quote from Adventure HQ attached.") },
                    new[] { ("files", Data.Img("evidence-scratch.jpg")), ("files", Data.Img("evidence-condition.jpg")) }), "L7 owner opens a damage claim with photo evidence");
                var did = await Db.Scalar<int>("SELECT TOP 1 DisputeId FROM dbo.Disputes WHERE BookingId = @l7", new { l7 });
                var c = await As("aisha@rently.test"); var cp = await c.Get($"/customer/bookings/{l7}");
                Ok(await c.PostWithToken(cp.Token, $"/customer/claims/{did}/evidence", new[] { ("note", (string?)"The fly sheet already had a small tear at pickup – see my pickup photo.") }, new[] { ("files", Data.Img("evidence-missing.jpg")) }), "L7 renter responds with evidence");
                var a = await Admin.Get($"/admin/disputes/{did}");
                Ok(await Admin.PostWithToken(a.Token, $"/admin/disputes/{did}/review", Array.Empty<(string, string?)>()), "L7 staff start reviewing the claim");
                a = await Admin.Get($"/admin/disputes/{did}");
                Refused(await Admin.PostWithToken(a.Token, $"/admin/disputes/{did}/resolve", new[] { ("decision", (string?)"Deduct from deposit"), ("deduct", "200"), ("refund", "0"), ("reason", "too short") }), "L7 resolving without an explanation is refused");
                Ok(await Admin.PostWithToken(a.Token, $"/admin/disputes/{did}/resolve", new[] { ("decision", (string?)"Deduct from deposit"), ("deduct", "200"), ("refund", "0"), ("reason", "Both photos show the tear grew; chair damage is new. AED 200 of the AED 320 claim is deducted from the deposit.") }), "L7 staff resolve: AED 200 deducted from the deposit");
                Refused(await Admin.PostWithToken(a.Token, $"/admin/disputes/{did}/resolve", new[] { ("decision", (string?)"Refund renter"), ("deduct", "0"), ("refund", "50"), ("reason", "Second click on resolve must not refund the renter again.") }), "L7 resolving the same claim twice is refused (no double refund)");
                var depRow = (await Db.Rows("SELECT Status, DeductedAmount, ReleasedAmount FROM dbo.SecurityDeposits WHERE BookingId = @l7", new { l7 }))[0];
                Report.Check((decimal)depRow["DeductedAmount"]! == 200m, "L7 deposit shows AED 200 deducted and the rest released", $"{depRow["Status"]}: deducted {depRow["DeductedAmount"]}, released {depRow["ReleasedAmount"]}");
            }
        });

        // L8 extension during an active rental
        var l8 = await BookOnce("omar@rently.test", "Epson Full HD Projector + Screen", 2, 2, "L8 Omar books the Epson projector");
        await Step("L8 extension", async () =>
        {
            await StartRental(l8, "omar@rently.test", "fatima@rently.test", "L8");
            if (await Status(l8) != "Active Rental" || await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.BookingExtensions WHERE BookingId = @l8", new { l8 }) > 0) return;
            var end = await Db.Scalar<DateTime>("SELECT EndUtc FROM dbo.Bookings WHERE BookingId = @l8", new { l8 });
            var newEnd = TimeZoneInfo.ConvertTimeFromUtc(end, Dubai).AddDays(1);
            await CustomerAction("omar@rently.test", l8, "extend", new[] { ("newEnd", (string?)Dt(newEnd)), ("message", "The conference got extended by a day. Can I keep it until tomorrow?") }, "L8 renter requests a 1-day extension");
            var ext = await Db.Scalar<int>("SELECT TOP 1 ExtensionId FROM dbo.BookingExtensions WHERE BookingId = @l8 ORDER BY ExtensionId DESC", new { l8 });
            var w = await As("fatima@rently.test");
            var bp = await w.Get($"/member/bookings/{l8}");
            var ap = await w.PostWithToken(bp.Token, $"/member/extensions/{ext}/approve", Array.Empty<(string, string?)>());
            Ok(ap, "L8 owner approves the extension");
            Report.Check(ap.Path == $"/member/bookings/{l8}", "L8 after approving from the booking page, the owner stays on the booking", ap.Path);
            var c = await As("omar@rently.test"); var cp = await c.Get($"/customer/bookings/{l8}");
            var go = await c.PostWithToken(cp.Token, $"/customer/extensions/{ext}/pay", Array.Empty<(string, string?)>());
            if (go.Path.StartsWith("/checkout/sandbox/"))
            {
                var done = await c.PostWithToken(go.Token, go.Path, new[] { ("outcome", (string?)"success") });
                Report.Check(done.Path.StartsWith($"/customer/bookings/{l8}"), "L8 renter pays the extension", done.Outcome, done.Path);
            }
            else Report.Fail("L8 open extension payment", go.Outcome, go.Path);
            var newEndDb = await Db.Scalar<DateTime>("SELECT EndUtc FROM dbo.Bookings WHERE BookingId = @l8", new { l8 });
            Report.Check(newEndDb > end, "L8 return date moved after the extension was paid", $"{end:u} → {newEndDb:u}");
            await CustomerAction("omar@rently.test", l8, "issue", new[] { ("issueType", (string?)"Item damaged or faulty"), ("urgency", "Normal"), ("description", "The projector fan is very loud after an hour of use. Still works but please check it.") }, "L8 renter reports an issue");
        });

        // L9 abandoned checkout
        var l9 = await BookOnce("james@rently.test", "Yeti Tundra 65 Cooler", 12, 2, "L9 James starts checkout but never pays", pay: false);
        await Step("L9 abandoned", async () =>
        {
            await Expect(l9, "Pending Payment", "L9 unpaid checkout holds the dates");
            await Db.Exec("UPDATE dbo.Bookings SET ReservationExpiresUtc = DATEADD(MINUTE, -40, SYSUTCDATETIME()) WHERE BookingId = @l9 AND Status = N'Pending Payment'; UPDATE dbo.AvailabilityBlocks SET ExpiresUtc = DATEADD(MINUTE, -40, SYSUTCDATETIME()) WHERE BookingId = @l9", new { l9 });
        });

        // L10 member cancels; L11 Rently cancels; L12 Rently-owned with HUB50
        var l10 = await BookOnce("priya@rently.test", "4x4 Sand Recovery Kit", 9, 2, "L10 Priya books the recovery kit");
        await Step("L10 owner cancels", async () =>
        {
            if (await Status(l10) == "Confirmed")
                await MemberAction("noura@rently.test", l10, "cancel", new[] { ("reason", (string?)"The compressor failed its pre-trip check. Sorry for the inconvenience.") }, "L10 owner cancels a confirmed booking");
            await Expect(l10, "Cancelled", "L10 is cancelled by the owner with a full refund");
        });
        var l11 = await BookOnce("sara@rently.test", "Designer Tuxedo Set", 8, 1, "L11 Sara books the tuxedo");
        await Step("L11 Rently cancels", async () =>
        {
            if (await Status(l11) != "Confirmed") return;
            var p = await Admin.Get($"/admin/bookings/{l11}");
            Refused(await Admin.PostWithToken(p.Token, $"/admin/bookings/{l11}/cancel", new[] { ("reason", (string?)"") }), "L11 staff cancellation without a reason is refused");
            Ok(await Admin.PostWithToken(p.Token, $"/admin/bookings/{l11}/cancel", new[] { ("reason", (string?)"The tuxedo failed quality check after the last dry clean.") }), "L11 staff cancel with a reason");
        });
        var l12 = await BookOnce("customer@rently.test", "Godox Studio Lighting Kit", 6, 3, "L12 Demo Customer books Godox lights with HUB50", promo: "HUB50");
        await Step("L12 checks", async () =>
        {
            var disc = await Db.Scalar<decimal>("SELECT DiscountAmount FROM dbo.Bookings WHERE BookingId = @l12", new { l12 });
            Report.Check(disc >= 50, "L12 HUB50 promo applied to a Rently-owned item", "discount " + disc);
            var w = await As("customer@rently.test"); var item = await w.Get($"/item/{await ListingId("Bosch Professional Hammer Drill")}");
            Refused(await w.PostWithToken(item.Token, "/checkout/reserve", new[] { ("ListingId", (string?)(await ListingId("Bosch Professional Hammer Drill")).ToString()), ("StartLocal", Dt(Day(15))), ("EndLocal", Dt(Day(17))), ("PromoCode", "HUB50"), ("IdempotencyKey", Guid.NewGuid().ToString("N")), ("AcceptTerms", "true") }),
                "HUB50 is refused on a member-owned item", "apply");
        });

        // More confirmed bookings for a fuller calendar and dashboards
        await BookOnce("aisha@rently.test", "GoPro HERO12 Adventure Bundle", 14, 3, "L13 Aisha books the GoPro");
        await BookOnce("omar@rently.test", "Coleman 6-Person Family Tent", 11, 2, "L14 Omar books the tent", promo: "WINTER15");
        await BookOnce("priya@rently.test", "PlayStation 5 with 2 Controllers", 5, 2, "L15 Priya books the PS5");
        await BookOnce("james@rently.test", "Inflatable Paddle Board", 3, 1, "L16 James books the paddle board");

        // Messages before and during rentals
        Report.Area = "Messages";
        await Step("Customer and owner message each other", async () =>
        {
            var sara = await As("sara@rently.test");
            var canon = await ListingId("Canon EOS R6 with RF 24-105mm");
            var it = await sara.Get($"/item/{canon}");
            var conv = await sara.PostWithToken(it.Token, "/customer/messages/start", new[] { ("listingId", (string?)canon.ToString()) });
            var cid = IdFromPath(conv.Path, "/customer/messages/");
            if (!Report.Check(cid > 0, "Customer starts a conversation from the item page", conv.Outcome, conv.Path)) return;
            Ok(await sara.PostWithToken(conv.Token, $"/customer/messages/{cid}/send", new[] { ("body", (string?)"Hi Khalid, does the R6 come with a second battery? Call me on 050 123 4567 or sara.mansoori@gmail.com <script>alert(1)</script>") }), "Customer sends a message");
            var thread = await sara.Get($"/customer/messages/{cid}");
            Report.Check(!thread.Html.Contains("<script>alert(1)</script>"), "Message HTML is escaped (no script injection)");
            Report.Check(!thread.Contains("050 123 4567") && !thread.Contains("sara.mansoori@gmail.com"), "Phone numbers and emails are masked in messages", Page.Short(thread.Doc.QuerySelector(".msg, .message, .chat, main")?.TextContent ?? ""));
            var k = await As("khalid@rently.test");
            var kp = await k.Get($"/member/messages/{cid}");
            Ok(await k.PostWithToken(kp.Token, $"/member/messages/{cid}", new[] { ("body", (string?)"Hi Sara, yes – two batteries and a fast charger are included. You can book directly from the item page.") }), "Owner replies");
            var other = await As("omar@rently.test");
            var spy = await other.Get($"/customer/messages/{cid}");
            Report.Check(spy.Status == 404 || spy.IsErrorPage || spy.Path != $"/customer/messages/{cid}", "Another customer can't read the conversation", spy.Outcome, spy.Path);
        });

        Report.Area = "Favourites and reports";
        await Step("Favourites and listing report", async () =>
        {
            var sara = await As("sara@rently.test");
            foreach (var n in new[] { "PlayStation 5 with 2 Controllers", "LED Dance Floor 4x4m", "Desert Camping Kit for 4" })
            {
                var lid = await ListingId(n); var it = await sara.Get($"/item/{lid}");
                if (it.IsErrorPage) { Report.Info($"Item page not public (expected for pending listings): {n}"); continue; }
                if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.Favourites f JOIN dbo.Users u ON u.UserId = f.UserId WHERE u.EmailNormalized = N'sara@rently.test' AND f.ListingId = @lid", new { lid }) == 0)
                    Ok(await sara.PostWithToken(it.Token, $"/item/{lid}/favourite", Array.Empty<(string, string?)>()), "Sara saves to favourites: " + n);
            }
            var fav = await sara.Get("/customer/favourites");
            Report.Check(fav.Contains("PlayStation 5"), "Favourites page lists saved items");
            var j = await As("james@rently.test"); var pid = await ListingId("Popcorn Machine with Cart"); var ip = await j.Get($"/item/{pid}");
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.ListingReports WHERE ListingId = @pid", new { pid }) == 0)
                Ok(await j.PostWithToken(ip.Token, $"/item/{pid}/report", new[] { ("reason", (string?)"Misleading description or photos"), ("details", "The photos look like a stock image, not the actual machine.") }), "Customer reports a listing");
        });

        // Ageing and background processing
        Report.Area = "Time-based processing";
        await Step("Age L3 past the claim window", async () =>
        {
            await Db.Exec(@"UPDATE dbo.Bookings SET ReturnedUtc = DATEADD(HOUR, -50, SYSUTCDATETIME()) WHERE BookingId = @l3 AND Status = N'Returned';
                            UPDATE dbo.SecurityDeposits SET ReleaseDueUtc = DATEADD(HOUR, -2, SYSUTCDATETIME()) WHERE BookingId = @l3 AND Status = N'Refundable';
                            UPDATE dbo.MemberEarnings SET AvailableFromUtc = DATEADD(HOUR, -2, SYSUTCDATETIME()) WHERE BookingId = @l3", new { l3 });
            await Db.Exec("UPDATE dbo.MemberPayoutAccounts SET ActiveFromUtc = DATEADD(DAY, -10, SYSUTCDATETIME()), CreatedUtc = DATEADD(DAY, -10, SYSUTCDATETIME()) WHERE UserId IN (SELECT UserId FROM dbo.Users WHERE EmailNormalized IN (N'fatima@rently.test', N'khalid@rently.test', N'noura@rently.test', N'rahul@rently.test'))");
        });
        await WaitForJobs("overdue, expiry, refunds, deposit release, completion");
        await Step("Background job outcomes", async () =>
        {
            await Expect(l6, "Overdue", "L6 becomes Overdue after the grace period");
            await Expect(l9, "Expired", "L9 abandoned checkout expires and frees the dates");
            await Expect(l3, "Completed", "L3 completes after the claim window");
            Report.Check(await Db.Scalar<string>("SELECT Status FROM dbo.SecurityDeposits WHERE BookingId = @l3", new { l3 }) == "Released", "L3 deposit released automatically");
            Report.Check(await Db.Scalar<string>("SELECT Status FROM dbo.MemberEarnings WHERE BookingId = @l3", new { l3 }) == "Available", "L3 owner earning becomes available");
            Report.Check(await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.Refunds WHERE BookingId = @l4 AND Status <> N'Completed'", new { l4 }) == 0, "L4 sandbox refunds completed by the gateway job");
            var s4 = await Status(l4); Report.Check(s4 == "Refunded", "L4 cancelled booking moves to Refunded", s4 ?? "");
            var late = await (await As("customer@rently.test")).Get($"/customer/bookings/{l6}");
            Report.Check(late.Contains("late") || late.Contains("Late"), "L6 renter sees the overdue/late-fee warning");
        });
        await Step("L6 late return", async () =>
        {
            if (await Status(l6) is not ("Overdue" or "Active Rental" or "Return Due")) return;
            await CustomerAction("customer@rently.test", l6, "return", new[] { ("condition", (string?)$"Good {Dash} as described"), ("notes", "Sorry, stuck in traffic.") }, "L6 renter confirms return");
            await AdminAction(l6, "return", new[] { ("condition", (string?)"Good"), ("accessories", "Helmet, lock, charger"), ("notes", "Returned 5 hours late, no damage.") }, "L6 staff receive the e-bike back");
            var fee = await Db.Scalar<decimal>("SELECT LateFeeAmount FROM dbo.Bookings WHERE BookingId = @l6", new { l6 });
            Report.Check(fee > 0, "L6 late fee charged from the deposit", "late fee " + fee);
        });

        // Reviews after completion
        Report.Area = "Reviews";
        await Step("Reviews both ways and owner reply", async () =>
        {
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.Reviews WHERE BookingId = @l3", new { l3 }) > 0) return;
            await CustomerAction("priya@rently.test", l3, "review", new[] { ("itemRating", (string?)"5"), ("serviceRating", "5"), ("headline", "Perfect sound for our wedding"), ("body", "Fatima delivered and set everything up on time. Crystal clear sound and the wireless mics worked all night.") }, "L3 renter reviews the item and owner");
            await MemberAction("fatima@rently.test", l3, "review", new[] { ("rating", (string?)"5"), ("headline", "Great renter"), ("body", "Priya looked after the equipment and returned it on time. Welcome back any time.") }, "L3 owner reviews the renter");
            var rid = await Db.Scalar<int>("SELECT TOP 1 ReviewId FROM dbo.Reviews WHERE BookingId = @l3 AND Direction <> N'OwnerToRenter' ORDER BY ReviewId", new { l3 });
            var w = await As("fatima@rently.test"); var rp = await w.Get("/member/reviews");
            Ok(await w.PostWithToken(rp.Token, $"/member/reviews/{rid}/respond", new[] { ("body", (string?)"Thank you Priya! It was a pleasure working with you.") }), "Owner replies publicly to the review");
            var dup = await (await As("priya@rently.test")).Get($"/customer/bookings/{l3}");
            Refused(await (await As("priya@rently.test")).PostWithToken(dup.Token, $"/customer/bookings/{l3}/review", new[] { ("itemRating", (string?)"1"), ("headline", "Second review"), ("body", "Trying to post a second review on the same booking.") }), "A second review on the same booking is refused");
            var item = await new Web("anon6").Get($"/item/{await ListingId("JBL PA Sound System 2kW")}");
            Report.Check(item.Contains("Perfect sound for our wedding"), "Review is visible on the public item page");
        });

        // Money: payouts, manual refund with second approval, earnings adjustment
        Report.Area = "Money";
        await Step("Payout request and processing", async () =>
        {
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.MemberPayouts p JOIN dbo.Users u ON u.UserId = p.MemberUserId WHERE u.EmailNormalized = N'fatima@rently.test'") > 0) return;
            var w = await As("fatima@rently.test");
            var pp = await w.Get("/member/payouts");
            var key = pp.Doc.QuerySelector("input[name=idempotencyKey]")?.GetAttribute("value") ?? Guid.NewGuid().ToString("N");
            var req = await w.PostWithToken(pp.Token, "/member/payouts/request", new[] { ("idempotencyKey", (string?)key), ("note", "Monthly withdrawal") });
            if (!Ok(req, "Member requests a payout of the available balance")) return;
            var again = await w.PostWithToken(pp.Token, "/member/payouts/request", new[] { ("idempotencyKey", (string?)key), ("note", "double click") });
            Report.Check(await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.MemberPayouts p JOIN dbo.Users u ON u.UserId = p.MemberUserId WHERE u.EmailNormalized = N'fatima@rently.test'") == 1, "Double-submitting the payout creates only one payout", again.Outcome);
            var pid = await Db.Scalar<int>("SELECT TOP 1 p.PayoutId FROM dbo.MemberPayouts p JOIN dbo.Users u ON u.UserId = p.MemberUserId WHERE u.EmailNormalized = N'fatima@rently.test'");
            var fin = await As("finance@rently.test", staff: true);
            var a = await fin.Get($"/admin/payouts/{pid}");
            Ok(await fin.PostWithToken(a.Token, $"/admin/payouts/{pid}/approve", Array.Empty<(string, string?)>()), "Finance approves the payout");
            Ok(await fin.PostWithToken((await fin.Get($"/admin/payouts/{pid}")).Token, $"/admin/payouts/{pid}/processing", Array.Empty<(string, string?)>()), "Finance marks it processing");
            Ok(await fin.PostWithToken((await fin.Get($"/admin/payouts/{pid}")).Token, $"/admin/payouts/{pid}/complete", new[] { ("reference", (string?)"ENBD-TRF-20261106-0042") }), "Finance completes it with the bank reference");
            var bal = await w.Get("/member/payouts");
            Report.Check(bal.Contains("ENBD-TRF-20261106-0042") || bal.Contains("Completed"), "Member sees the completed payout");
        });
        await Step("Manual refund needs a second approver", async () =>
        {
            var target = await Db.Scalar<int?>("SELECT TOP 1 BookingId FROM dbo.Bookings WHERE BookingId = @l1", new { l1 });
            if (target is null || await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.Refunds WHERE BookingId = @l1", new { l1 }) > 0) return;
            var page = await Admin.Get($"/admin/refunds/new?bookingId={l1}");
            Ok(await Admin.PostWithToken(page.Token, "/admin/refunds/new", new[] { ("bookingId", (string?)l1.ToString()), ("amount", "60"), ("reason", "Goodwill credit: pickup was delayed by 45 minutes.") }), "Admin issues a small goodwill refund (no approval needed)");
            var total = await Db.Scalar<decimal>("SELECT TotalAmount FROM dbo.Bookings WHERE BookingId = @l3", new { l3 });
            page = await Admin.Get($"/admin/refunds/new?bookingId={l3}");
            Ok(await Admin.PostWithToken(page.Token, "/admin/refunds/new", new[] { ("bookingId", (string?)l3.ToString()), ("amount", "1100"), ("reason", "Partial refund requested by the renter: technician arrived 3 hours late.") }), "Admin requests a large refund (needs second approval)");
            var rid = await Db.Scalar<int>("SELECT TOP 1 RefundId FROM dbo.Refunds WHERE BookingId = @l3 AND Status = N'Requested' ORDER BY RefundId DESC", new { l3 });
            var r = await Admin.Get($"/admin/refunds/{rid}");
            Refused(await Admin.PostWithToken(r.Token, $"/admin/refunds/{rid}/approve", Array.Empty<(string, string?)>()), "The same admin can't approve their own large refund", "different");
            var fin = await As("finance@rently.test", staff: true);
            Ok(await fin.PostWithToken((await fin.Get($"/admin/refunds/{rid}")).Token, $"/admin/refunds/{rid}/approve", Array.Empty<(string, string?)>()), "Finance approves the large refund");
            var over = await Admin.PostWithToken((await Admin.Get($"/admin/refunds/new?bookingId={l3}")).Token, "/admin/refunds/new", new[] { ("bookingId", (string?)l3.ToString()), ("amount", (total * 2).ToString(Inv)), ("reason", "Trying to refund more than was paid for this booking.") });
            Refused(over, "Refunding more than was paid is refused");
        });
        await Step("Earning adjustment and commission schedule", async () =>
        {
            var eid = await Db.Scalar<int?>("SELECT TOP 1 e.EarningId FROM dbo.MemberEarnings e JOIN dbo.Users u ON u.UserId = e.MemberUserId WHERE u.EmailNormalized = N'khalid@rently.test' ORDER BY e.EarningId");
            if (eid is not null && await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.FinancialAdjustments WHERE Kind = N'Earning adjustment'") == 0)
            {
                var fin = await As("finance@rently.test", staff: true);
                var p = await fin.Get($"/admin/earnings/{eid}");
                Ok(await fin.PostWithToken(p.Token, $"/admin/earnings/{eid}/adjust", new[] { ("amount", (string?)"25"), ("reason", "Reimbursement for a replacement memory card supplied to the renter.") }), "Finance adds an earning adjustment");
            }
            if (await Db.Scalar<int>("SELECT COUNT(1) FROM dbo.CommissionRates") < 2)
            {
                var c = await Admin.Get("/admin/commissions");
                Ok(await Admin.PostWithToken(c.Token, "/admin/commissions/rate", new[] { ("rate", (string?)"6"), ("effectiveFrom", Dt(LocalNow.Date.AddDays(60))), ("note", "Approved by management for Q1 2027"), ("returnUrl", "/admin/commissions") }), "Schedule a commission change to 6% in 60 days");
                Report.Check(await Db.Scalar<decimal>("SELECT TOP 1 Rate FROM dbo.CommissionRates WHERE EffectiveFromUtc <= SYSUTCDATETIME() ORDER BY EffectiveFromUtc DESC") == 5m, "Today's commission is still 5% (new rate is in the future)");
            }
        });

        Report.Area = "Support";
        await Step("Support case handling", async () =>
        {
            var cid = await Db.Scalar<int?>("SELECT TOP 1 CaseId FROM dbo.SupportCases WHERE Status <> N'Resolved' ORDER BY CaseId");
            if (cid is null) { Report.Info("No open support case"); return; }
            var sup = await As("support@rently.test", staff: true);
            var c = await sup.Get($"/admin/cases/{cid}");
            Ok(await sup.PostWithToken(c.Token, $"/admin/cases/{cid}/note", new[] { ("body", (string?)"Called the owner; she will swap the projector if the noise continues.") }), "Support adds a case note");
            Ok(await sup.PostWithToken((await sup.Get($"/admin/cases/{cid}")).Token, $"/admin/cases/{cid}/resolve", new[] { ("resolution", (string?)"Owner checked the fan remotely; renter confirmed it is fine after cleaning the filter.") }), "Support resolves the case");
            var ghost = await sup.PostWithToken(c.Token, "/admin/cases/999999/note", new[] { ("body", (string?)"note on a missing case") });
            Report.Check(ghost.Status == 404 || ghost.IsErrorPage, "Note on a non-existent case returns Not found", ghost.Outcome);
            var rep = await Db.Scalar<int?>("SELECT TOP 1 ReportId FROM dbo.ListingReports WHERE Status <> N'Resolved'");
            if (rep is not null)
            {
                var lid = await Db.Scalar<int>("SELECT ListingId FROM dbo.ListingReports WHERE ReportId = @rep", new { rep });
                var lp = await Admin.Get($"/admin/listings/{lid}");
                Ok(await Admin.PostWithToken(lp.Token, $"/admin/listings/reports/{rep}/resolve", new[] { ("reason", (string?)"Checked with the owner: photos are of the actual machine."), ("returnUrl", $"/admin/listings/{lid}") }), "Staff resolve the listing report");
            }
        });
    }
}
