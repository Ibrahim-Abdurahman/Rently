# Business flow inventory

Source: controllers (`qa/raw/routes.json`), `Rently/Services/Domain.cs` (status machine), `Rently/Services/BookingService.cs`, `PaymentService.cs`, `FinanceService.cs`, settings catalog. Scenario matrices with results: `qa/scenarios-booking.md`, `qa/scenarios-listing.md`, `qa/scenarios-account.md`, `qa/scenarios-support.md`.

## 1. Rental booking (the main flow)

**Entry points:** home search (item/emirate/dates) → browse; category tile → `/c/{slug}`; browse card → `/item/{id}`; favourites → item; featured/popular on home → item; "Message owner" → messages → item; landing page `/rently.html` → "Browse rentals". Admin cannot create a booking on behalf of a customer (no such action).

**Options / variants on the item page:** start date + pickup time, end date + return time (15-minute slots inside the listing's pickup/return hours), optional extra charges (`ChargeIds`, per-booking or per-day), promo code, terms checkbox, idempotency key. Price = daily rate × days with 3/7/28-day discounts, + extra charges, − promo, + service fee (15 %, setting), + VAT (5 %, setting); deposit held separately; commission (5 %, setting) deducted from member earning. Currency is always AED (setting with one option).

**Who can book:** customers (and members renting from others) with a verified email; identity (Emirates ID/passport) required before first booking when `registration.requireId` is on. Guests see "Log in to book". Owners cannot book their own item.

**Date rules:** no past dates; minimum notice = max(listing `MinNoticeHours`, setting `booking.minNoticeHours` 2 h); min/max days per listing capped by setting `booking.maxDays` 90; pickup time inside listing hours; availability blocks (confirmed bookings + buffer hours + member blocks + unexpired reservations) must be free; reservation held 15 minutes (setting) during checkout.

**Payment methods offered:** one – pay the full amount online now (rental + fees + VAT + deposit). Modes: **Sandbox** (simulated, labelled, used on live), **Stripe Test**, **Stripe Live** (Stripe Checkout; webhook `/payments/webhook/stripe`). There is no deposit-only/advance payment, no pay-on-pickup/cash, no wallet, no bank transfer, no Apple/Google Pay (Stripe Checkout would offer wallets when Live/Test).

**Status lifecycle (`BookingStatus`):** Pending Payment → (Pending Owner Approval) → Confirmed → Ready for Pickup → Collected → Active Rental → (Extension Requested) → Return Due → (Overdue) → Returned → Completed; side branches Cancellation Requested → Cancelled, Rejected, Expired, Disputed, Refund Pending → Refunded. Missing from the machine: **No-show** (never picked up) and **Rescheduled** (no reschedule action exists; customer must cancel and rebook).

**Actors and transitions:**

| Transition | Customer | Member (owner) | Admin | System job |
|---|---|---|---|---|
| Reserve / pay | `/checkout/reserve`, `/checkout/{id}/pay`, sandbox confirm | – | – | expire unpaid reservation after 15 min |
| Approve / decline request | – | `/member/bookings/{id}/approve`, `/decline` | `/admin/bookings/{id}/decide` | expire owner approval after SLA → refund |
| Mark ready | – | `/ready` | `/ready` | – |
| Hand over (pickup) | `/customer/bookings/{id}/pickup` (confirm code) | `/pickup` | `/pickup` | – |
| Return | `/return` | `/return` (condition: Good / Minor wear / Damaged / Missing parts) | `/return` | Return Due 12 h before end; Overdue after grace |
| Extend | `/extend` request, `/customer/extensions/{id}/pay` | `/member/extensions/{id}/approve`, `/decline` | `/admin/extensions/{id}/decide` | closed when booking ends |
| Cancel | `/cancel` (full refund ≥ 48 h before pickup; 50 % rental refund later; deposit always refunded) | `/member/bookings/{id}/cancel` (not within 24 h of pickup; customer fully refunded) | `/admin/bookings/{id}/cancel` | – |
| Report issue / claim | `/issue` (support case), `/claim` (damage dispute + evidence) | `/claim`, evidence | `/admin/disputes/{id}/review`, `/resolve`, `/evidence` | – |
| Review | `/review` after Completed | `/review` of renter, `/member/reviews/{id}/respond` | moderate `/admin/reviews` | – |
| Refund | automatic on cancel/reject/expire | – | `/admin/refunds/new`, approve/reject/retry (second approver above 1,000 AED) | `ProcessPendingRefundsAsync` |
| Deposit | – | – | `/admin/deposits/{id}/settle` (release / deduct) | released after claim window |
| Payout | – | `/member/payouts/request` (min 100 AED, after completion) | approve → processing → complete / fail / reject | – |

**Notifications wired (event keys, 56):** booking.requested / request_received / new_for_owner / new_rently / confirmed / ready / rejected / cancelled / cancelled_owner / expired_refunded / returned / overdue (+_owner, +_admin); reminder.pickup / pickup_owner / return; extension.requested / approved / rejected / paid; refund.updated / completed; deposit.released / min / max; dispute.opened / opened_against / resolved; review.received; payment.failed; payout.*; case.opened / reply / resolved; contact.received; listing.*; member.*; account.*; message.new. Channels: In-app always; Email and SMS when a template exists and the user's preference allows (SMS only to verified mobiles, quiet hours 22–08, daily cap).

## 2. Listing (member supply)

Entry: `/member/listings/new`. Options: category/subcategory/custom fields, condition, prices (daily/weekly/monthly), 3/7/28-day discounts, deposit, replacement value, min/max days, notice, buffer, pickup/return hours, pickup location, instant booking, cancellation policy (Flexible/Moderate/Strict), extra charges, photos (min 3), specs. Statuses: Draft → Pending Approval → Published / Rejected; Paused, Archived, Deleted; availability blocks. Admin: approve/reject/status/feature, reports on listings. Rently-owned inventory is managed by admin at `/admin/inventory` (items, photos, maintenance, status) and sits in the same catalogue.

## 3. Member onboarding

Register (customer) → verify email → `/customer/become-member` (display name, bio, pickup address, emirate, ID type/number/expiry, bank name/IBAN, documents) → admin `/admin/members/applications/{id}` approve / reject / request-info (customer replies at `/customer/become-member/reply`) → member portal unlocked; admin can suspend / reinstate / change tier.

## 4. Account

Register, email verification link, resend verification, login (rate-limited, lockout after failed attempts – setting), logout, forgot/reset password (60-minute token), change password, sessions list + revoke, mobile OTP verification, identity document upload and admin verification, notification preferences per event × channel, language (EN/AR), close account.

## 5. Support

Contact form (guest or user) → `/admin/cases` contact messages; booking issue → support case (`/admin/cases/{id}` notes, reply to customer, resolve, reopen); damage claims → disputes; message threads (customer ↔ member, admin can read, post, remove messages, change status; users can report a message); reviews and review reports.

## 6. Money (admin)

Payments list/detail/reconcile, refunds (new/approve/reject/retry), deposits settle, commissions rate, member earnings adjust, payouts workflow, reports (bookings, financial, members, inventory; CSV/Excel/PDF/print), audit log.

## 7. Content (admin)

CMS pages (versions, restore), banners, FAQ, featured categories/listings, footer links, homepage sections, promotions (codes: percent/fixed, min amount, usage limit, validity), categories/subcategories/custom fields, SEO settings, notification templates (per event × channel × language).
