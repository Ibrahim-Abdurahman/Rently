# Rently — QA report

Date: 4 November 2026 · Build 1.0.0

This report says exactly what was checked, how, and what was **not** checked. Nothing below is claimed as tested
unless it was actually executed.

## 1. Build environment and its limits

| Item | Status |
|---|---|
| .NET SDK | 10.0.114 (runtime 10.0.14) |
| NuGet access | **Blocked** in the build environment. The project was compiled against API-compatible stand-in packages for `Microsoft.Data.SqlClient`, `BCrypt.Net-Next`, `QuestPDF`, `QRCoder`, `Serilog`, `xUnit`, made only for this build and **not included in the ZIP**. The shipped project references the real packages, which your machine restores from nuget.org. |
| SQL Server | **Not available** in the build environment. No script or query has been executed against SQL Server. |
| Consequence | **The first run on your machine against SQL Server is the real end-to-end test.** If something fails there, the error page stays friendly and the cause is written to `Rently/App_Data/logs`. |

## 2. What was verified, and how

| # | Check | Method | Result |
|---|---|---|---|
| 1 | Whole solution compiles (C# + 141 Razor views) | `dotnet build` (warnings for nullable references treated as errors) | **Pass**, 0 errors |
| 2 | Unit tests | 129 test cases executed (see `TEST-REPORT.md`) | **129 / 129 pass** |
| 3 | Integration test project compiles | `dotnet build` | Pass (not executed — no SQL Server) |
| 4 | Application starts; dependency injection graph valid | Ran the built app in Development mode (scope + build validation on) | Pass |
| 5 | Behaviour when the database is down | Started without SQL Server; requested pages | Pass – friendly 503 page, no stack trace, error logged |
| 6 | Every page renders | Started the app with a **sandbox-only fake data layer** (empty results / blank rows; not shipped), signed in as a test customer-member and a test Super Admin, and requested all 180 GET route variants (anonymous, user, admin) | **151 × 200, 14 expected redirects, 9 expected 404, 4 expected 503 (error/maintenance pages), 0 server errors** (the two 500s are the `/error/1` page itself) |
| 6b | Every page renders in Arabic | Same crawl with Arabic selected | **Same result: 151 × 200, 0 server errors.** Public, customer and member pages render `lang="ar" dir="rtl"`; sampled pages contain no untranslated text other than user data (names, emails) and the "English" switch button. Admin pages stay `lang="en" dir="ltr"` |
| 6c | Arabic coverage | Static check of every translatable string in public/customer/member code against `Resources/ar/*.json` (1,800+ entries) | All customer-facing strings translated; the only unmatched keys are icon names and admin/setup-only messages (English by design) |
| 7 | Logout + Back/refresh | After logout, `/customer` redirects to login; signed-in pages send `Cache-Control: no-store`; JS reloads pages restored from the back-forward cache | Pass (with the fake data layer; server-side session revocation itself needs SQL Server to observe) |
| 8 | CSRF | POST without anti-forgery token | Pass – 400 |
| 9 | Role separation | Customer cookie on `/admin` → admin login; staff cookie on `/customer` → customer login | Pass |
| 10 | Every POST form has an anti-forgery token | Static scan of all views | Pass – 0 missing |
| 11 | Every admin action has a server-side permission check | Static scan of 181 admin actions | Pass – 0 missing |
| 12 | Every link and form target resolves to a route | Static scan: 387 internal links/actions vs 327 routes | Pass – 0 unresolved (2 reported were a fragment link and a dynamic route that do resolve) |
| 13 | Every view referenced by a controller exists | Static scan | Pass |
| 14 | SQL references tables/columns that exist | Static cross-check of every `dbo.Table`, `alias.Column`, INSERT column list and UPDATE SET target in code against the schema | Pass – only 3 checker false positives (`[Key]` column, a C# lambda) |
| 15 | T-SQL syntax | Parsed every batch with `sqlglot` (T-SQL dialect) | 17 batches, 0 parse errors. Note: sqlglot falls back to a generic parse for some DDL, so this is a partial check |
| 16 | No SQL built from user input | Reviewed all 22 interpolated SQL strings | Pass – all interpolations are fixed fragments, allow-listed sort/filter keys or generated `@p` parameter lists |
| 17 | No OS command execution | Search for `Process`, `ProcessStartInfo`, shells | Pass – none |
| 18 | No inline scripts / event-handler attributes (CSP) | Static scan | Pass – none |
| 19 | `Html.Raw` only on sanitised content | Static scan | Pass – 3 uses, all `HtmlSanitizer.Sanitize(...)` |
| 20 | Every setting has a consumer | Unit test scanning the code for each `SettingKeys` constant | Pass |
| 21 | No placeholder/demo text or demo credentials | Search | Pass |
| 22 | Security headers | HTTP response inspection | Pass – CSP, nosniff, X-Frame-Options DENY, Referrer-Policy, Permissions-Policy, COOP |

## 3. Not verified here (do this on your machine)

1. Run the SQL scripts on SQL Server 2019/2022 (first real check of the DDL and seed).
2. `dotnet test Tests/Rently.IntegrationTests` against a test database (double-booking concurrency, payment → commission → earnings → deposit, cancellation refunds, append-only audit).
3. A full manual pass with real data: register → verify ID (staff) → apply as member → approve → list item → approve listing → book (Sandbox) → pickup → return → deposit release → payout.
4. PDF receipts/statements and QR codes (QuestPDF and QRCoder were stand-ins here).
5. Password hashing (BCrypt was a stand-in here; the real library is referenced).
6. Stripe in Test mode with your test keys and the Stripe CLI webhook forwarder; then Live.
7. SMTP and SMS delivery with your provider credentials.
8. Visual review in Arabic (right-to-left) and English in browsers (Chrome, Edge, Safari, Firefox) and on phones. Pages reuse the prototype's CSS, but layouts were not compared screenshot-by-screenshot with real data.

## 4. Known issues and limitations

| Area | Issue | Impact / workaround |
|---|---|---|
| Uploads | Images are not re-encoded and EXIF/GPS metadata is not stripped; no antivirus scan | Run AV on the uploads folder; add an imaging library later |
| Payouts | A payout request always takes the whole available balance | By design; shown in the UI |
| Deposits | Deposits are captured with the payment and refunded later (no card pre-authorisation/hold) | Documented; Stripe manual capture can be added later |
| Payouts | Bank transfers are made outside Rently; staff record the bank reference | Bank batch CSV export provided |
| Pricing | Hourly pricing column exists but rentals are priced in days | Hourly rentals are Phase 2 |
| Backup | In-app backup uses a 60 s command timeout | Use SQL Agent jobs for large databases |
| Staff name | A staff member's renamed display name shows after next sign-in | Minor |
| Banners | Click counting not implemented | Minor |
| Browse | No "distance from me" filter | Minor |
