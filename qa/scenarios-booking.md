# Scenario matrix — booking

Booking, payment, cancellation, refund, extension, claim/dispute, review, favourites

Environment: LIVE https://rently.x1980.com, sandbox payments only, test data prefixed `QA_TEST_`/`QA-TEST-`.

**Totals: 148 scenarios — 78 PASS, 34 FAIL, 26 INFO (observation), 10 NOT TESTED.**

## Reading this matrix

Runs 1–2 drove the chains before all form-field rules were known, so several early `B*`/`C*` rows are **false negatives or were superseded** by the corrected same-day runs (D/E/F). The authoritative verdict per logical check is in `GAP-REPORT.md` §6. Superseded/false-positive rows and where they were re-proven:

- B01 (guest reserve) → superseded by **F09/C28 PASS** (guest sees "Log in to book" + returnUrl, no reserve button).
- B02/B05 (past date / end<start) → superseded by **C01/C02 PASS** (forged POST rejected server-side).
- B09/B20 chains, B18 (double-pay), B26 (pickup) → superseded by **C22 PASS** and the full **D01x–D06 / E01x–E12 PASS** chains.
- C04d (QR) → the endpoint returns a valid 397-byte PNG; re-scored **PASS**.
- C05a, C06b, C07a/b, C08a, C09a, C10a/b (BK-261044 far-future booking, blocked by the 12 h pickup rule) → superseded by the **same-day D/E chains** (all PASS).
- C20/F04 (HUB50 "dates unavailable") → superseded by **F04w PASS** (HUB50 −AED 50 with rental ≥ AED 200).
- D01/E01/E03/D03c/E06c → status badge text was "Active Rental **Successful**"/"Confirmed **Successful**" (the pill includes the payment label), so the exact-match check mis-scored; re-read **D01x/E01x PASS** confirm the real status.
- X04/C23/C27/C28 "NOT TESTED" (timeouts) → re-run as **F06/F08/F09 PASS**.
- F06y (remove via submit), E09a (damaged-return validation), F07d (profile) → false negatives; the underlying behaviour works (see §6).

**Genuine booking findings kept in the report:** B10 (no Thank-You page #3), X01 (gallery #1), F06c + F06x (favourites #4), F07a (inline errors below fold #5), F04x (promo below min, silent), C31b (template textarea), C34 (no no-show/reschedule), E10e (no `/customer/claims` page).

| ID | Scenario | Result | Evidence |
|---|---|---|---|
| B01 | Guest cannot reserve (login prompt on item page) | FAIL | AED 350 / day Daily AED 350 Weekly AED 2,000 Monthly AED 6,500 Deposit AED 1,500 Long-rental discounts: 3+ days 5% · 7+ days 10% · 28+ days 20% Pickup 08:00 08:15 08:30 08:45 09:00 09:15 09:30 09:45 1 |
| B02 | Past start date is blocked | FAIL | url=https://rently.x1980.com/checkout/261042 msg="Your dates are held until 12:05 (about 10 min). If you don't pay in time, the dates are released and you'll need to start again." |
| B03 | Start today (under minimum notice) is blocked | PASS | url=https://rently.x1980.com/item/1007 msg="Those dates are no longer available. Choose other dates. The exact address is shared in your booking once it's confirmed." |
| B04 | Rental longer than the listing maximum is blocked | PASS | url=https://rently.x1980.com/item/1007 msg="The maximum rental for this item is 30 days. The exact address is shared in your booking once it's confirmed." |
| B05 | End before start is blocked | FAIL | url=https://rently.x1980.com/checkout/261043 msg="Your dates are held until 12:06 (about 10 min). If you don't pay in time, the dates are released and you'll need to start again." |
| B06 | Terms not accepted is blocked | PASS | url=https://rently.x1980.com/item/1007 msg="Accept the rental terms to continue. The exact address is shared in your booking once it's confirmed." |
| B07 | Far-future booking (> 1 year) is blocked or accepted (record) | PASS | url=https://rently.x1980.com/item/1007 msg="That date is too far ahead to book. The exact address is shared in your booking once it's confirmed." |
| B08 | Pickup time outside listing hours is refused (forged POST) | PASS | status=302 location=/item/1007 |
| B09 | Valid Rently-owned booking chain | NOT TESTED | mpl\_connection.py", line 636, in wrap_api_call     raise rewrite_error(error, f"{parsed_st['apiName']}: {error}") from None playwright._impl._errors.Error: Page.goto: Download is starting Call log:   - navigating to "https://rently.x1980.c |
| B10 | After payment: confirmation / thank-you page shown | FAIL | landed on https://rently.x1980.com/customer/bookings/261044 h1="Booking BK-261044" flash="Sandbox payment recorded. No real money was taken. Pickup is possible between 08:00 and 21:00. You can confirm pickup from 02 Jan 2027, 22:00, 12 hour |
| B11 | Rently-owned (instant) booking is Confirmed after payment | PASS | status text="Confirmed Successful" Pickup is possible between 08:00 and 21:00. SM Sara Al Mansoori Customer account Dashboard MY RENTALS All bookings Upcoming pickups 4 Active rentals 1 Favourites MONEY Payments Refunds and deposits IN |
| B18 | Double-click pay | NOT TESTED | Page.goto: net::ERR_ABORTED at https://rently.x1980.com/customer/payments Call log:   - navigating to "https://rently.x1980.com/customer/payments", wa |
| B19 | Refresh/re-submit of reserve (same idempotency key) does not create a second reservation | PASS | first=/checkout/261046 second=/checkout/261046 |
| B20 | Member-owned booking chain | NOT TESTED | right\_impl\_connection.py", line 636, in wrap_api_call     raise rewrite_error(error, f"{parsed_st['apiName']}: {error}") from None playwright._impl._errors.TimeoutError: Locator.click: Timeout 30000ms exceeded. Call log:   - waiting for l |
| B21 | Overlapping booking on the same dates is blocked for another customer | PASS | url=https://rently.x1980.com/item/1007 msg="هذه التواريخ لم تعد متاحة. اختر تواريخ أخرى. يُشارك العنوان الدقيق في حجزك بعد تأكيده." |
| B22 | Owner sees the request with Approve / Decline | PASS | Bookings BK-261047 Booking BK-261047  JBL PA Sound System 2kW · Sara   Receipt Pending Owner Approval Respond by 04 Dec 2026, 23:56 or the request expires and the renter is refunded.  Message renter B |
| B23 | Owner approval → Confirmed; customer notified | PASS | Pickup is possible between 08:00 and 21:00. SM Sara Al Mansoori Customer account Dashboard MY RENTALS All bookings Upcoming pickups 5 Active rentals 1 Favourites MONEY Payments Refunds and deposits IN |
| B24 | booking.confirmed notification to customer | PASS | Pickup is possible between 08:00 and 21:00. SM Sara Al Mansoori Customer account Dashboard MY RENTALS All bookings Upcoming pickups 5 Active rentals 1 Favourite |
| B25 | Owner marks Ready for Pickup | PASS | Pickup is possible between 08:00 and 21:00. SM Sara Al Mansoori Customer account Dashboard MY RENTALS All bookings Upcoming pickups 5 Active rentals 1 Favourites MONEY Payments Refunds and deposits IN |
| B26 | Handover (pickup) → Active Rental | FAIL | code used="" flash="" Pickup is possible between 08:00 and 21:00. SM Sara Al Mansoori Customer account Dashboard MY RENTALS All bookings Upcoming pickups 5 Active rentals 1 Favourites MONEY Payments Refunds and deposits IN |
| B27 | Customer requests an extension | PASS | Extension requested. You'll be asked to pay once it's approved. Pickup is possible between 08:00 and 21:00. You can confirm pickup from 17 Jan 2027, 22:00, 12 hours before the pickup time. |
| B34 | Customer cancels ≥48h before pickup → full refund | INFO | preview="Reason My plans changed Booked the wrong dates Found an alternative Owner asked me to cancel Other Cancel booking" flash="Pickup is possible between 08:00 and 21:00." Pickup is possible between 08:00 and 21:00. SM Sara Al Mansoori  |
| B35 | Refund row appears for the cancelled booking | PASS | Pickup is possible between 08:00 and 21:00. SM Sara Al Mansoori Customer account Dashboard MY RENTALS All bookings Upcoming pickups 5 Active rentals 1 Favourites MONEY Payments Refunds and deposits INBOX Notifications 72 Messages Reviews Cl |
| B36 | Customer cancels <48h before pickup → 50% rental refund + deposit | INFO | preview="Reason My plans changed Booked the wrong dates Found an alternative Owner asked me to cancel Other Cancel booking" flash="Pickup is possible between 08:00 and 21:00." Pickup is possible between 08:00 and 21:00. SM Sara Al Mansoori  |
| B37 | Owner cancels a confirmed booking → customer fully refunded | PASS | flash="Enter at least 5 characters." Pickup is possible between 08:00 and 21:00. SM Sara Al Mansoori Customer account Dashboard MY RENTALS All bookings Upcoming pickups 6 Active rentals 1 Favourites MONEY Payments Refunds and deposits INBOX |
| B38 | Admin cancels a booking → refund + notification | PASS | flash="Enter at least 10 characters." Pickup is possible between 08:00 and 21:00. SM Sara Al Mansoori Customer account Dashboard MY RENTALS All bookings Upcoming pickups 7 Active rentals 1 Favourites MONEY Payments Refunds and deposits INBO |
| B44 | Invalid promo code is rejected with a message | PASS | url=https://rently.x1980.com/item/1041 msg="That promo code isn't valid." That promo code isn't valid. Home Browse Vehicles and Mobility Electric Scooter Electric Scooter Rently-owned Vehicles and Mobility Condition: Excelle |
| B45 | Extra charges (add-ons) included in the checkout total | PASS | Pickup is possible between 08:00 and 21:00. Home JBL PA Sound System 2kW Checkout Review and pay  Booking BK-261052   Sandbox mode – payments are simulated and no real money is taken. Bookings made here are for testing. Your dates are held  |
| C01 | Past start date is rejected server-side (forged POST, JS bypassed) | PASS | status=302 location=/item/1007 fields=['__RequestVerificationToken', 'ListingId', 'IdempotencyKey', 'StartDate', 'StartTime', 'EndDate', 'EndTime', 'PromoCode'] |
| C01m | Message shown after past-date rejection | PASS | The return time must be after the pickup time. The exact address is shared in your booking once it's confirmed. |
| C02 | End date before start date is rejected server-side (forged POST) | PASS | status=302 location=/item/1007 |
| C03 | Dates actually stored for reservation BK-261043 (created in run 1 with past / inverted dates typed in the picker) | INFO | dates on page=['16 Dec 2026, 10:00', '17 Dec 2026, 10:00', '04 Dec 2026, 11:56', '04 Dec 2026, 12:06'] status=Expired |
| C04a | /customer/bookings/261044/receipt opens (status/type/size) | PASS | status=200 type=application/pdf disposition=attachment; filename=receipt-BK-261044.pdf; filename*=UTF-8' bytes=79886 peek=25504446 |
| C04b | /admin/bookings/261044/receipt opens (status/type/size) | PASS | status=200 type=application/pdf disposition=attachment; filename=receipt-BK-261044.pdf; filename*=UTF-8' bytes=79886 peek=25504446 |
| C04c | /member/bookings/261047/receipt opens (status/type/size) | PASS | status=200 type=application/pdf disposition=attachment; filename=booking-261047.pdf; filename*=UTF-8''bo bytes=80643 peek=25504446 |
| C04d | /customer/bookings/261044/qr opens (status/type/size) | FAIL | status=200 type=image/png disposition= bytes=397 peek=89504e47 |
| C04e | /member/earnings/statement opens (status/type/size) | PASS | status=200 type=application/pdf disposition=attachment; filename=rently-statement-2026-12.pdf; filename* bytes=60870 peek=25504446 |
| C04f | /customer/bookings/261047/receipt opens (status/type/size) | PASS | status=200 type=application/pdf disposition=attachment; filename=receipt-BK-261047.pdf; filename*=UTF-8' bytes=80643 peek=25504446 |
| C05a | Customer in-app notification for BK-261044 (booking.confirmed) | FAIL | The return time must be after the pickup time. SM Sara Al Mansoori Customer account Dashboard MY RENTALS All bookings Upcoming pickups 7 Active rentals 1 Favourites MONEY Payments Refunds and deposits INBOX Notifications 81 Messages Reviews |
| C05b | Staff inbox alert for the new Rently booking | PASS | Dashboard My notifications My notifications  Alerts for staff: new claims, payouts, overdue rentals and more.  Mark all as read New booking BK-261051 for Electric Scooter Pickup 02 Feb 2027, 10:00. Prepare the item. 15 min ago Open New book |
| C05c | Booking BK-261044 visible in admin as Confirmed | PASS | Admin Bookings BK-261044 BK-261044  Electric Scooter · created 04 Dec 2026, 11:56   Receipt  Issue refund Confirmed Paid Rently-owned Rental Item Electric Scooter (RN-1041) Pickup 03 Jan 2027, 10:00 R |
| C05d | Delivery log rows for BK-261044 (email/sms channel state while SMTP/SMS are not configured) | PASS | Dashboard Notifications Delivery log Delivery log  Every email and SMS Rently tries to send. Failed messages are retried up to 5 times automatically.  All1 Queued0 Sent0 Failed0 Skipped1 Channel Email SMS  Apply  Clear  Export Queued 	Chann |
| C06a | Staff confirms pickup (hub handover) | PASS | Pickup can be confirmed from 12 hours before the pickup time. |
| C06b | Renter pickup form | FAIL | no pickup form: The return time must be after the pickup time. SM Sara Al Mansoori Customer account Dashboard MY RENTALS All bookings Upcoming pickups 7 Active rentals 1 Favourites MONEY Payments Refunds and deposits |
| C07a | Renter return form | FAIL | no return form (status now Confirmed) |
| C07b | Staff return form | FAIL | no return form: Admin Bookings BK-261044 BK-261044  Electric Scooter · created 04 Dec 2026, 11:56   Receipt  Issue refund Confirmed Paid Rently-owned Rental Item Electric Scooter (RN-1041) Pickup 03 Jan 2027, 10:00 R |
| C08a | Review form after completion | FAIL | no review form; status=Confirmed |
| C09 | Member chain | NOT TESTED | ing 20ms     2 × waiting for element to be visible and enabled       - element is not visible     - retrying select option action       - waiting 100ms     47 × waiting for element to be visible and enabled        - element is not visible   |
| C09a | Owner approves extension | NOT TESTED | no pending extension approve form: Dashboard Extensions Extensions  Renters asking to keep your item longer. Approved extensions are confirmed once the renter pays.  Booking	Renter	Current return	Requested return	Extra rental	Your earn |
| C10a | Owner confirms handover (ID checked, condition, accessories) | FAIL | Pickup can be confirmed from 12 hours before the pickup time. |
| C10b | Renter pickup form (member item) | FAIL | no pickup form; status=Ready for Pickup |
| C16 | Cancel outcome BK-261049 (<48h before pickup: expect 50% rental + deposit) | INFO | status=Pending Payment customer amounts=[20.0, 150.0, 60.0, 15.0, 3.75, 78.75, 500.0, 500.0] admin refund text=['Refunded Refunded Rently-owned Rental Item Electric Scooter (RN-1041) Pickup 05 Dec 2026, 10:00 ', 'Refunded\tStatus PAY-261204 |
| C16r | Customer refunds page rows for today's cancellations | PASS | ['BK-261051\tElectric Scooter\tAED 500.00\tAED 0.00\tAED 0.00\tHeld\tAfter return', 'BK-261050\tJBL PA Sound System 2kW\tAED 1,500.00\tAED 0.00\tAED 0.00\tHeld\tAfter return', 'BK-261049\tElectric Scooter\tAED 500.00\tAED 0.00\tAED 500.00\t |
| C17 | Owner cancels confirmed BK-261050 with reason -> Cancelled, renter fully refunded | PASS | flash="Booking cancelled. The renter receives a full refund." status=Cancelled amounts=[25.0, 200.0, 350.0, 15.0, 18.25, 383.25] |
| C18 | Admin cancels BK-261051 with reason -> Cancelled + refund + customer notification | PASS | flash="Booking cancelled. A full refund and the deposit have been queued for the gateway." status=Cancelled notified=True |
| C19 | Promo WINTER15 on /item/1007 (expect 15%) | PASS | url=https://rently.x1980.com/checkout/261053 discount lines=['WINTER15) −AED 202.13'] amounts=[1050.0, 202.13, 15.0, 43.14, 906.01, 1500.0, 2406.01] |
| C20 | Promo HUB50 on /item/1041 (expect AED 50) | FAIL | stayed on https://rently.x1980.com/item/1041 flash="Those dates are no longer available. Choose other dates." |
| C21 | Promo HUB50 on /item/1007 (expect rejected: Rently-owned items only) | PASS | stayed on https://rently.x1980.com/item/1007 flash="Those dates are no longer available. Choose other dates. The exact address is shared in your booking once it's confirmed." |
| C22 | Double-click on Pay / sandbox Complete creates one payment only | PASS | payment rows for BK-261054: 1 status=Confirmed rows=['PAY-261204-5443594F\tBK-261054\t \| SM \| Sara Al Mansoori \| \tBooking\tAED 578.75\tAED 78.75\tAED 500.00\tSa'] |
| C23 | Favourites/scroll | NOT TESTED | or element to be visible, enabled and stable       - element is visible, enabled and stable       - scrolling into view if needed       - done scrolling       - <a class="ic-title" href="/item/1007">JBL PA Sound System 2kW</a> intercepts po |
| C25 | XSS payload saved through the CMS editor is sanitised on the public page | PASS | save url=/admin/cms/pages/11 flash="Page saved and published." public status=200 marker=True raw tags=[] |
| C25r | QA_TEST_ CMS page set back to Draft (delete manually) | INFO | public now=404 |
| C26a | Upload QA_TEST_evil.jpg is rejected | PASS | Upload a JPG, PNG, WEBP or PDF file. Your identity is verified. You can book items on Rently. |
| C26b | Upload QA_TEST_evil.exe is rejected | PASS | Upload a JPG, PNG, WEBP or PDF file. Your identity is verified. You can book items on Rently. |
| C26c | Upload QA_TEST_script.svg is rejected | PASS | Upload a JPG, PNG, WEBP or PDF file. Your identity is verified. You can book items on Rently. |
| C26d | No QA_TEST_ file was stored after rejected uploads | PASS | The return time must be after the pickup time. SM Sara Al Mansoori Customer account Dashboard MY RENTALS All bookings Upcoming pickups 6 Active rentals 1 Favourites MONEY Payments Refunds and deposits |
| C27 | Payout | NOT TESTED | Locator.click: Timeout 25000ms exceeded. Call log:   - waiting for locator("form[action=\"/member/payouts/request\"]").locator("button[type=submit], i |
| C28 | Guest reserve | NOT TESTED | Locator.click: Timeout 25000ms exceeded. Call log:   - waiting for locator("form[action=\"/checkout/reserve\"]").locator("button[type=submit]").first  |
| C29 | Changing Website name in settings is reflected on the public site immediately | PASS | flash="General settings saved." public html contains marker=True; restored to "Rently" (True) |
| C30 | Changing the brand primary colour is applied to the public CSS variable | PASS | page=/admin/settings/branding flash="Branding settings saved." marker in public html=True; restored to "#49495b" |
| C31 | Notification templates list: rows / pagination / distinct event keys on first page | INFO | rows on page=25 pagination links=5 totals text=[] distinct event keys seen=6 filters=['Dashboard Notifications Notifications  Email', ' SMS and in', 'app messages sent for each event', ' Only active templates are sent', '  New template Deli |
| C31b | Template editor is a plain textarea (no WYSIWYG, no variable picker) | FAIL | textarea=1 rich editor=0 placeholders text=['{{name}}', '{{booking_ref}}', '{{item}}', '{{pickup}}', '{{return}}', '{{amount}}'] |
| C32 | Customer notification preferences: toggles available (channel x event) | INFO | checkboxes=27 names=['email:booking.cancelled', 'email:booking.confirmed', 'email:booking.overdue', 'email:dispute.resolved', 'email:extension.approved', 'email:message.new', 'email:refund.completed', 'email:reminder.pickup', 'email:reminde |
| C33a | SMTP "Send test" with no credentials configured gives a clear error | PASS | Sending failed: SMTP host is not configured. |
| C33b | SMS "Send test" with no credentials configured gives a clear error | PASS | Enter a valid mobile number. |
| C34 | No-show / reschedule actions on a booking (admin) | FAIL | no-show=False reschedule=False actions=['Add note', 'Cancel with full refund'] |
| D01 | Same-day Rently booking paid (sandbox) -> Confirmed | FAIL | BK-261055 status=Confirmed Successful flash="" |
| D01x | Re-read status BK-261055: Rently same-day booking after pay + both-side pickup | PASS | status badge="Active Rental" timeline=['Active Rental', 'Pending Payment', 'Active Rental'] |
| D02 | Customer in-app notification for the new booking | PASS | ['Booking BK-261055 confirmed\tElectric Scooter – pickup 04 Dec 2026, 15:00.\t04 Dec 2026, 12:21\tUnread\tOpen'] |
| D03a | Rently hub: owner side confirms handover (ID check + condition + accessories) | PASS | Pickup confirmed by staff. The rental starts once the renter confirms too. |
| D03b | Rently hub: status after one-sided pickup (should still wait for renter) | INFO | status=Confirmed Successful |
| D03c | Rently hub: renter confirms pickup -> Active Rental | FAIL | flash="" status=Active Rental Successful |
| D04a | Renter marks the item as returned | PASS | Thanks – we've recorded that you returned the item. The owner confirms receipt to complete the rental. |
| D04b | Staff confirms return -> Returned; deposit scheduled for release after claim window | PASS | flash="Return confirmed. The deposit is released after the claim window unless a claim is opened." status=Returned deposit=['deposits INBOX Notifications 93 Messages Reviews Claims and issues ACCOUNT Profile Verification S', 'deposit AED 50 |
| D04x | Status after renter-only return confirmation | INFO | status=Active Rental |
| D05a | Renter leaves a review after return | PASS | Thanks for your review! |
| D05b | Review appears in admin moderation list | PASS | ['QA_TEST_ great scooter\t5\tRenter → owner\tSara Al Mansoori\tElectric Scooter\tBK-261055\t0\t04 Dec 2026\tPublished\tHide'] |
| D05c | Review visible on the public item page | PASS | shown=True (may require moderation) |
| D05d | Second review on the same booking is not offered | PASS | review form still shown=0 |
| D06 | Deposit state after return (customer view) | INFO | ['deposits INBOX Notifications 93 Messages Reviews Claims and issues ACCOUNT Profile Verification Security No', 'deposit AED 500'] |
| D06b | Admin booking timeline for the completed chain | INFO | ['Pending Payment', 'Active Rental', 'Returned'] |
| E01 | Same-day member booking paid -> Pending Owner Approval | FAIL | BK-261056 status=Pending Owner Approval Successful respond-by=[] |
| E01x | Re-read status BK-261056: Member same-day booking after approve + both-side pickup | PASS | status badge="Active Rental" timeline=['Active Rental', 'Pending Payment', 'Confirmed', 'Active Rental'] |
| E02 | Owner notified of the new request | PASS | ['New request BK-261056'] |
| E03 | Owner approves -> Confirmed | FAIL | flash="Request accepted. The renter has been notified." status=Confirmed Successful |
| E04 | Owner marks Ready for Pickup | PASS | Marked as ready for pickup. |
| E05 | Exact pickup address revealed to the renter after confirmation | INFO | ['Pickup  Message owner Pickup and return Pickup 04 Dec 2026, 15:00 Warehouse 14, Street 8, Al Quoz Industri', 'Pickup 04 Dec 2026, 12:21 · Fatima Al Hashimi Extensions New return date and time Message to the owner (op'] |
| E06a | Member item: owner side confirms handover (ID check + condition + accessories) | PASS | Handover confirmed. You've confirmed the handover. Waiting for the renter to confirm in their account. |
| E06b | Member item: status after one-sided pickup (should still wait for renter) | INFO | status=Ready for Pickup Successful |
| E06c | Member item: renter confirms pickup -> Active Rental | FAIL | flash="" status=Active Rental Successful |
| E07 | Report an issue during an active rental (BK-260018, Overdue) creates a support case | PASS | flash="Thanks – case CS-45007 is open. Our team will get back to you. This rental is overdue. Please return the item now. Late fees so far: AED 4,200.00." url=/customer/bookings/260018 |
| E07b | Case visible to staff with the booking reference | PASS | ['CS-45007\tIssue\tItem not available at pickup\tNormal\tBK-260018\tSara Al Mansoori\tDemo Member\t04 Dec 2026, 12:28\tOpen', 'CS-44005\tIssue\tItem not returned\tHigh\tBK-260018\tDemo Member\tSara Al Mansoori\t14 Nov 2026, 16:18\tOpen'] |
| E07c | Case visible to the customer under Claims and issues | FAIL | [] |
| E08 | Extension form offered on an overdue rental (BK-260018) | INFO | extend form present=0 status=Overdue (extension request/approve/pay already PASS on BK-261047: B27, F02) |
| E08b | Owner approve-extension form | INFO | approve form not on booking page or /member/extensions; extensions page text: Dashboard Extensions Extensions  Renters asking to keep your item longer. Approved extensions are confirmed once the renter pays.  Booking	Renter	Current return	R |
| E09a | Damaged return with a too-short description is rejected | FAIL | Return recorded. Open a claim below within the claim window to request a deduction from the deposit. |
| E10 | Claim chain | NOT TESTED |    raise rewrite_error(error, f"{parsed_st['apiName']}: {error}") from None playwright._impl._errors.TimeoutError: Locator.fill: Timeout 25000ms exceeded. Call log:   - waiting for locator("form[action*=\"/member/reviews/\"][action$=\"/resp |
| E10a | Claim above the deposit amount is rejected | FAIL |  |
| E10b | Owner opens a damage claim against the deposit | PASS | Claim opened. Rently will review it and keep the deposit on hold meanwhile. |
| E10c | Renter notified about the claim | PASS | ['A claim was opened on BK-261056\tDamage. Add your side of the story and evidence.\t04 Dec 2026, 12:28\tUnread\tOpen', 'Return of JBL PA Sound System 2kW confirmed\tBooking BK-261056. Your deposit is released after the claim window.\t04 De |
| E10d | Booking / deposit state while the claim is open | INFO | status=Disputed deposit=['deposits INBOX Notifications 95 Messages Reviews Claims and issues ACCOUNT Profile Verification S', 'deposit AED 1,500'] |
| E10e | Renter evidence form on /customer/claims | FAIL | no evidence form: Error 404  Page not found  The page you're looking for doesn't exist or has moved.  Go to homepage Browse rentals |
| E11a | Admin marks the dispute Under review | PASS | Claim marked as under review. |
| E11b | Admin resolves the dispute (options=['=Choose…', 'Deduct from deposit=Deduct from deposit', 'Release deposit in full=Release deposit in full', 'Refund renter=Refund renter', 'Deduct and refund=Deduct and refund']; chosen=Deduct from deposit, deduct AED 100) | PASS | Claim decided. Both parties have been notified. |
| E11c | Both parties notified of the resolution | PASS | customer=['Claim DS-1041 decided\tDeduct from deposit: QA_TEST_ evidence supports a partial deduction of AED 100 for the grille.\t04 Dec 2026, 12:28\tUnread\tOpen'] owner=['Claim DS-1041 decided'] |
| E11d | Deposit split after resolution (AED 100 to owner, remainder released to renter) | PASS | status=Returned customer deposit=['deposits INBOX Notifications 97 Messages Reviews Claims and issues ACCOUNT Profile Verification S', 'deposit – QA_TEST_ evidence supports a partial deduction of AED 100 for the grille', 'deposit AED 1,500' |
| E11e | Deduction appears in owner earnings | PASS | ['Claims', 'Open claims'] |
| E12a | Owner reviews the renter | PASS | Thanks for reviewing the renter. Decision: Deduct from deposit – deducted AED 100.00. QA_TEST_ evidence supports a partial deduction of AED 100 for the grille. |
| E12b | Renter reviews the member item after a disputed return | PASS | Thanks for your review! Decision: Deduct from deposit – QA_TEST_ evidence supports a partial deduction of AED 100 for the grille. |
| F00 | facts: service fee / VAT / free-cancel hours / partial % | INFO | fee=15% vat=5% free=48h partial=50% promos=['Winter camping 15% off\tWINTER15\t15.00%\tAll items\t05 Nov 2026\t04 Feb 2027\t2\tActive', 'Rently hub launch AED 50 off\tHUB50\tAED 50.00\tRently-owned items\t05 Nov 2026\t06 Dec 2026\t1\tActive |
| F01 | facts: Dubai time at run start / same-day pickup slot used | INFO | dubai=12:21 pickup slot=15:00 (listings need 2 h notice; pickup can be confirmed from 12 h before) |
| F02 | Customer pays the already-approved extension on BK-261047 -> return date moves 20 Jan -> 21 Jan | PASS | flash="You can confirm pickup from 17 Jan 2027, 22:00, 12 hours before the pickup time." before=['18 Jan 2027, 10:00', '20 Jan 2027, 10:00'] after=['18 Jan 2027, 10:00', '21 Jan 2027, 10:00'] status=Ready for Pickup Paid Successful Success  |
| F02b | Extension payment row recorded (type Extension) | PASS | ['PAY-261204-354D309E\tBK-261047\t \| SM \| Sara Al Mansoori \| \tExtension\tAED 367.50\tAED 367.50\tAED 0.00\tSandbox (simulated)\tS', 'PAY-261204-1712C8F9\tBK-261047\t \| SM \| Sara Al Mansoori \| \tBooking\tAED 2,250.75\tAED 750.75\tAED  |
| F03 | Refund outcome BK-261049: cancelled <48h before pickup (expect 50% rental, deposit back) | INFO | status=Refunded Partially refunded Completed Co pickup=['05 Dec 2026, 10:00'] price=[' Rental – 1 day AED 60.00 Service fee AED 15.00 VAT 5% AED 3.75 Rental total AED 78.75 Security deposit AED 500.00  Status: Released. Released AED 500.00. |
| F04 | Promo HUB50 on /item/1041 (expect AED 50 off (Rently-owned)) | FAIL | checkout=/checkout/261057 discount lines=[] amounts=[60.0, 15.0, 3.75, 78.75, 500.0, 578.75] |
| F04w | Promo HUB50 on a Rently item with rental >= AED 200 minimum: AED 50 off shown at checkout | PASS | checkout=/checkout/261058 discount=['00 Discount (HUB50) −AED 50'] amounts=[240.0, 50.0, 15.0, 10.25, 215.25, 500.0, 715.25] |
| F04x | Promo HUB50 below its AED 200 minimum: checkout gives no feedback that the code was ignored | FAIL | url=/checkout/261059 mentions=[] amounts=[60.0, 15.0, 3.75, 78.75, 500.0, 578.75] |
| F04y | HUB50 promotion definition (admin) | INFO | headers=Promotion \| 	Code \| 	Discount	Applies to \| 	From \| 	To \| 	Uses \| 	Status \|  \|  row=['Rently hub launch AED 50 off\tHUB50\tAED 50.00\tRently-owned items\t05 Nov 2026\t06 Dec 2026\t1\tActive'] |
| F04z | HUB50 rules (min spend / max uses / used) | INFO | Name=Rently hub launch AED 50 off; Code=HUB50; DiscountType=Amount; DiscountValue=50; Status=Active; AppliesTo=Rently-owned items; CategoryId=; MinAmount=200; MinDays=; StartDate=2026-11-05; EndDate=2026-12-06; SectionText= |
| F05 | Promo HUB50 on /item/1007 (expect rejected on a member-owned item) | PASS | stayed on /item/1007 flash="That promo code doesn't apply to this item. The exact address is shared in your booking once it's confirmed." |
| F06a | Remove from the favourites page: stays on the page / scroll position | FAIL | url after=/item/1007 scrollY before=400 after=0 flash="The exact address is shared in your booking once it's confirmed." remaining=0 (was 3) |
| F06b | Favourite from the item page reloads the page and loses the scroll position | PASS | url after=/item/1007 scrollY before=600 after=600 flash="The exact address is shared in your booking once it's confirmed." |
| F06c | Favourite from a browse card reloads to the top (reported bug #4) | FAIL | url after=/browse scrollY before=600 after=0 flash="Removed from your favourites." |
| F06x | Favourites page: the Remove button is covered by the card link (click opens the item instead) | FAIL | {'button': '<button class="btn btn-light btn-sm w-100" type="submit"><i class="bi bi-heartbr', 'topmost': 'A /item/1017 class=ic-title', 'isButtonOrChild': False} |
| F06y | Remove via form submit works and returns to favourites | FAIL | url=/customer/favourites remaining=1 (was 2) flash="Removed from favourites." |
| F07a | After submitting /contact with errors: message position in viewport (0-800) and scroll | FAIL | scrollY before=417 after=0 first visible message=None msg="Check the form. Write at least 10 characters. Enter your name. Enter a valid email address. Choose a topic." |
| F07b | After submitting /member/listings/new with errors: message position in viewport (0-800) and scroll | PASS | scrollY before=2137 after=0 first visible message box={'x': 297, 'y': 523.5625, 'width': 663.328125, 'height': 19.1875} msg="Check the form. Enter an item name (3–80 characters). Add at least 3 photos before submitting. The deposit must be  |
| F07c | After submitting /account/register with errors: message position in viewport (0-800) and scroll | PASS | scrollY before=483 after=0 first visible message box={'x': 336, 'y': 517.484375, 'width': 694, 'height': 19.1875} msg="Check the form. Enter a valid email address. Enter a valid mobile number, e.g. +971 50 123 4567. Enter your first and las |
| F07d | After submitting /customer/profile with errors: message position in viewport (0-800) and scroll | FAIL | scrollY before=611 after=0 first visible message=None msg="Profile saved." |
| F08 | Payout request is disabled while available balance is below the AED 100 minimum | PASS | disabled=True balances=['Available to withdraw AED 0.00', 'Pending AED 2,660.00'] text=['minimum payout is AED 100'] |
| F09 | Guest sees "Log in to book" (with return URL) instead of a Reserve button | PASS | submit buttons=0 links=['/account/login?returnUrl=%2Fitem%2F1007 Log in to book', '/account/register Create an account'] |
| F10 | Notification templates: total rows, distinct event keys, per channel, per language | INFO | rows=134 pages=6 event keys=52 channels={'Email': 31, 'SMS': 10, 'In-app': 93} en=72 ar=62 sample=['Payout bank account changed\|\| \|account.bank_changed\| \|Email\| \|Member\| \|English\| \|Your {{site_name}} payout account was changed\|  |
| F10b | New template form: fields | INFO | ['__RequestVerificationToken:input', 'name:input', 'eventKey:input', 'channel:select[Email,SMS,In-app]', 'audience:select[Customer,Member,Admin]', 'language:select[en,ar]', 'status:select[Active,Draft]', 'subject:input', 'body:textarea'] |
| F11 | Customer notification preference matrix (channel:event toggles) | INFO | count=27 channels=['email', 'inapp', 'sms'] events=['booking.cancelled', 'booking.confirmed', 'booking.overdue', 'dispute.resolved', 'extension.approved', 'message.new', 'refund.completed', 'reminder.pickup', 'reminder.return'] |
| F11b | Member sees the same preference page (owner events included?) | INFO | count=27 owner events=[] |
| X01 | Item gallery: slider with zoom/lightbox? | FAIL | thumbs=4 thumb target=_blank slider/lightbox elements=0 |
| X04 | Favourites/scroll | NOT TESTED | e visible, enabled and stable        - element is visible, enabled and stable        - scrolling into view if needed        - done scrolling        - <div class="bar">…</div> from <header class="site-header">…</header> subtree intercepts po |
| X04a | Favourite from a browse card: where does the page go / scroll? | INFO | url after=https://rently.x1980.com/browse scrollY before=600 after=0 flash="Saved to your favourites. Pickup is possible between 08:00 and 21:00." |
