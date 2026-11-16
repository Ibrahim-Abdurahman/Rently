# Rently UAT runner

Drives a running Rently site the way people use it — real pages, real forms (with antiforgery tokens), photo
uploads, sandbox payments — and checks the outcome of every step. It also **creates the demo data**: staff and
roles, customers, members (through the real application flow), listings with photos, Rently inventory, CMS
content, and bookings in every lifecycle state. Results of the last run: `Documentation/UAT-REPORT.md`.

**Use a local or test database only.** The `finish` phase resets every `@rently.test` account to the password
`Demo@2026`, and some steps move booking dates in the database to simulate time passing (pickup day, late
return, end of the claim window).

## Run it

```powershell
# 1. Demo photos (once)
powershell -File Tests/Rently.Uat/make-images.ps1 -OutDir Tests/Rently.Uat/img

# 2. Start Rently (Development, Sandbox payments) on any port, e.g. from Visual Studio (https://localhost:57118)

# 3. Run all phases, or one: seed | lifecycle | decline | checks | crawl | finish
dotnet run --project Tests/Rently.Uat -- all https://localhost:57118
```

Environment variables: `RENTLY_UAT_CONNECTION` (defaults to the local `Rently` database, Windows auth) and
`RENTLY_REPO` (repository root, found automatically).

The first run expects the three accounts created at setup (`admin@`, `customer@`, `member@rently.test`).
Phases skip records that already exist, so they can be re-run; a repeated `lifecycle` run reports bookings that
have already moved on (e.g. "expected Returned, is Completed") — that is expected.

Each request uses its own simulated client IP (`X-Forwarded-For` from localhost), so the per-IP login and form
rate limits don't slow the run down. Results are printed and saved to `results-<phase>.json`.

| Phase | What it covers |
|---|---|
| seed | Public pages, contact form, Rently locations, staff and roles (incl. forced first password change), categories, promo codes, settings, sign-up, ID upload and verification (incl. rejection and resubmission), member applications (incl. IBAN validation and "more information" flow), listings (validation, approval, rejection and resubmission, pause, blocked dates, featuring), inventory and maintenance, banners, FAQ, CMS pages |
| lifecycle | Bookings with promo codes and extra charges, double-booking and input protection, owner approval, handovers, returns, late fees, damage claims and resolution, extensions, cancellations by renter/owner/Rently, abandoned checkout, messages (escaping and contact masking), favourites, listing reports, background jobs (overdue, expiry, refunds, deposit release, completion), reviews, payouts, refunds with second approval, earning adjustments, commission schedule, support cases |
| decline | Owner declines a request-to-book; full refund and freed dates |
| checks | Access between customers/members, staff role permissions, private files, webhook signature, login errors, logout, registration rules, Arabic/RTL, extension decline, become-member validation |
| crawl | Every page reachable from each portal as each role, every parameterless admin route, all reports, CSV/Excel/PDF exports, receipts, QR codes, statements, search |
| finish | Resets demo passwords to `Demo@2026` and prints a data summary |
