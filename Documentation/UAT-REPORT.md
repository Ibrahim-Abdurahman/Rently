# User acceptance test — Rently 1.1.1

**Date:** 6 November 2026 · **Build:** 1.1.1 (see `CHANGELOG.md`) · **Environment:** local Windows 11, SQL Server 2022,
.NET 10, Development settings, payments in **Sandbox** mode.

## Verdict

**Accepted for demo / pilot, with the open items below.** Every public, customer, member and admin page opens without
an error for the roles that should see it. All core business flows were completed end to end, including signing up,
becoming a member, listing items, booking, paying, handing over, returning, claims, refunds, payouts and reviews.
The UAT found **27 defects**, including 4 involving money, plus one wrong figure in the README (38 reports; there are 37).
All 27 defects are fixed and re-tested. Six minor observations remain open.

## How it was tested

* The UAT runner (`Tests/Rently.Uat`) used the site like a person would:
  * It opened real pages and submitted real forms, with their security tokens.
  * It uploaded photos and ID images and paid through the sandbox checkout.
  * It acted as 21 people at once: 7 staff, 6 customers, 5 members and the 3 original demo accounts.
* **About 420 checks** were run. Each one records what was expected, what happened and the page it ended on.
* **Negative tests** tried things that must be refused, such as wrong IBANs, double bookings, other people's records, staff without permission, weak passwords and script injection. Each must be refused with a clear message, not an error page.
* **Crawl:** the runner followed every link from each portal as each role, **1,627 pages** in total. It also opened every admin route, all 37 reports, and the CSV, Excel and PDF exports.
* **Time-based steps** (pickup day, late return, end of the 48-hour claim window) were simulated by moving booking dates in the database. The app's own background jobs then did the processing: overdue status, checkout expiry, refunds, deposit release and completion.
* **After the fixes**, the unit tests (129), integration tests (9, including 2 new ones) and the UAT phases were re-run, and all passed.

**Not covered:**
* Visual layout and phone-sized screens.
* Browser-only behaviour such as calendars, confirmation pop-ups and charts.
* Real Stripe payments.
* Email and SMS delivery. No mail or SMS server is configured, so staff verified emails from the admin panel.
* Accessibility and load testing.

A short manual pass in a browser on desktop and on a phone is recommended before going live.

## Results by area

| Area | Result |
|---|---|
| Public website | All pages, search and filters, categories, item pages, live price quote, contact form, Arabic right-to-left layout — pass |
| Accounts | Register, weak, duplicate and unverified users refused, login error doesn't reveal which accounts exist, logout, sessions — pass |
| ID verification | Upload, staff verify, reject with reason, resubmit, expired document refused — pass |
| Become a member | Application, IBAN validation, request for more information and reply, approval, member portal opens straight away — pass after fixes 1, 2 |
| Listings | Create with photos, 3-photo minimum, draft, approve, reject and resubmit, pause/unpause, blocked dates, switch to request-to-book, featuring — pass |
| Bookings | Promo codes, extra charges, 5% commission, double booking, own item, past dates, outside pickup hours, unaccepted terms — pass |
| Rental lifecycle | Owner approve and decline, ready, both-side handover, return, late fee from deposit, extension and payment, cancellations by renter, owner and Rently, abandoned checkout expiry, completion — pass after fixes 4, 5, 9, 12 |
| Claims | Claim above the deposit refused, evidence from both sides, staff review and resolve, second resolve refused — pass after fixes 6, 7, 11 |
| Money | Sandbox payments, refunds (full, partial, goodwill), second approver for large refunds, refunds above the amount paid refused, deposit release, earnings, payouts (approve, processing, paid, double-submit), commission schedule, earning adjustment — pass after fix 3 |
| Messages and reviews | Conversation, HTML escaped, phone numbers and emails masked, other users blocked, reviews both ways, owner reply, second review refused — pass |
| Admin portal | Staff and custom roles, forced first password change, locations, inventory and maintenance, categories, CMS (banners, FAQ, pages, featured, promotions), settings, support cases, listing reports, search, 37 reports, exports — pass after fixes 13–26 |
| Permissions | Support, finance, content, listings and custom roles limited correctly, exports blocked without permission, private files protected — pass after fixes 20, 21, 25 |

## Defects found and fixed

| # | Area | Problem | Severity |
|---|---|---|---|
| 1 | Become a member | After any error the IBAN and ID number fields were emptied, and the grey placeholder looked like a real IBAN. The message said "21 digits" when the real problem was the check digits. | High (blocked sign-up) |
| 2 | Portals | "Dashboard" was highlighted in the sidebar on Profile, Security, Become a member and similar pages. | Low |
| 3 | Payments | A payment completed after the booking was cancelled or expired was kept, with no booking and no refund. | Critical |
| 4 | Checkout | A booking could expire while its Stripe payment page could still be paid. | High |
| 5 | Customer booking | The pickup form appeared days early and was then refused; it now appears 12 hours before pickup, with a note before that. | Medium |
| 6 | Claims | The claim window after completion was twice the setting, and the claim form showed when the server would refuse it. | Medium |
| 7 | Claims | Two people submitting a claim at the same moment could open two claims on one booking. | Medium |
| 8 | Claims | An empty file field broke claim and evidence submission. | Medium |
| 9 | Member | Approving or declining an extension from the booking page jumped to the extensions list. | Low |
| 10 | Member | Editing another member's pickup location gave a server error; deleting the default location left no default. | Medium |
| 11 | Disputes | If resolving a claim failed part-way, the renter refund was kept, and a second click could refund twice. | Critical |
| 12 | Member | A conversation could be started on an unpaid booking. | Low |
| 13 | Admin bookings | A booking could be cancelled with no reason. | Medium |
| 14 | Admin members | Reinstating a member also re-published listings that staff had hidden for other reasons. | Medium |
| 15 | Inventory | Maintenance could be saved without a start date (it became the year 0001). | Medium |
| 16 | Listings | Hiding or suspending a listing sent the "not approved" message (new template added; upgrade script 003). | Low |
| 17 | CMS | After a validation error on a system page, it showed a Delete button and lost its history. | Medium |
| 18 | Admin | Notes and messages on records that don't exist were written to the audit log. | Low |
| 19 | Reviews | Pending reviews could only be hidden from the list, not published. | Low |
| 20 | Permissions | Creating a role needed "Edit" rather than "Create"; banners, promotions, FAQs and footer links could be created with "Edit" only. | Medium |
| 21 | Permissions | The admin dashboard showed revenue, deposit, payout and audit figures to every role, including Support. | High |
| 22 | Admin | `/admin/refunds/new` opened without a booking showed "Page not found". | Low |
| 23 | Registration | The emirate was checked against a fixed list instead of the configurable one. | Low |
| 24 | Payments | The extension payment redirect wasn't restricted to Stripe, unlike checkout. | Low |
| 25 | Exports | Staff exports were allowed when a page had no permission set. | Medium |
| 26 | Dependencies | A library with a known high-severity vulnerability (`System.Security.Cryptography.Pkcs` 9.0.4) was in use; updated to 10.0.14. | High |
| 27 | Become a member | The "reply" box had no minimum length, although the server requires 5 characters. | Low |

The README said there are 38 reports; there are 37. The README and feature report are corrected.

## Open observations (not fixed)

1. If a form arrives with two different security tokens, the admin portal shows "Something went wrong" instead of "Your session has expired". Browsers never send this, so it's cosmetic.
2. "Save draft" on a listing still requires all fields except photos. Consider a lighter draft save.
3. After logging in, members land on the customer dashboard. Consider opening the member dashboard instead.
4. Emirates ID numbers are not format-checked (784-YYYY-NNNNNNN-C with check digit); any 6–20 letters and digits are accepted.
5. Settings are cached in each server's memory. With more than one server, a settings change needs a restart or a shared cache.
6. Email and SMS need real providers configured before go-live (Admin › Settings › Email/SMS); payments must be switched to Stripe Test, then Live.

## Demo data and logins

All demo accounts use the password **`Demo@2026`**. Payments are Sandbox only. On login pages, in Development mode only, the
"Demo accounts" box fills these in with one click.

**Staff** (`/admin/login`):

| Email | Role |
|---|---|
| admin@rently.test | Super Admin |
| ops@rently.test | Operations Manager |
| finance@rently.test | Finance Manager |
| support@rently.test | Support Agent |
| listings@rently.test | Listing Manager |
| content@rently.test | Content Editor |
| weekend@rently.test | Weekend Supervisor (custom role) |

**Customers and members** (`/account/login`):

| Email | Who |
|---|---|
| member@rently.test | Demo Member: PS5, piano, MacBook (draft) |
| khalid@rently.test | Khalid's Camera Kit: Sony, Canon, DJI, GoPro |
| fatima@rently.test | Fatima Events & Party: PA system, LED floor (pending approval), projector, bouncy castle, popcorn machine |
| rahul@rently.test | Rahul Tools & DIY: drill, pressure washer, ladder, tile cutter |
| noura@rently.test | Desert Camping Co.: tent, camping kit, cooler, recovery kit |
| customer@rently.test | Customer with a late-returned Rently e-bike and a booking for the Godox lights |
| sara@rently.test | Customer with several bookings, favourites and messages |
| omar@rently.test | Customer with an active rental (one extension paid, one declined) and a resolved support case |
| priya@rently.test | Customer with a completed booking and reviews |
| james@rently.test | Customer with refunded and expired bookings, and an ID rejection history |
| aisha@rently.test | Arabic-speaking customer with a damage claim and a pending member application |

**Bookings:**
* 18 in total.
* Statuses covered: Confirmed, Pending Owner Approval, Active Rental, Returned (late fee; damage claim), Completed, Rejected, Expired and Refunded.

**Rently-owned stock:**
* 6 items across 2 hubs: Dubai Marina and Al Reem.
* One item has a maintenance job scheduled.

**Website content:**
* 3 banners and featured listings.
* Promo codes WINTER15 and HUB50.
* A new FAQ and a "Safety tips" page.

## Re-running the UAT

See `Tests/Rently.Uat/README.md`. Use a local or test database only: the runner resets demo passwords and simulates time.
