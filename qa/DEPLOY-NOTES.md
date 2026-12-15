# Rently — deployment notes for the server team

_Written for: the server/ops team deploying Rently to production (IIS + SQL Server). Updated 4 Dec 2026, after the Phase-2 build (all QA fixes F-01…F-14)._

The application is an ASP.NET Core (self-contained, win-x64) MVC app that runs behind IIS. It talks to SQL Server over ADO.NET. SMS, SMTP and the payment gateway are **coded but intentionally stubbed** — the app runs end-to-end in sandbox mode without any of them. You do **not** need third-party keys to go live; you add them later from the admin panel when the client has accounts.

---

## 1. What we need from you

This is the only genuine blocker. Everything else below we can do or has defaults.

| # | Item | Why |
|---|------|-----|
| 1 | **SQL Server connection** for production: server host/instance, database name, and a SQL login (user + password) with `db_owner` (or at least DDL + DML) on that database. | The app's connection string `ConnectionStrings:Rently`. |
| 2 | **Deploy access** to the IIS site: FTP/web-deploy path or RDP, plus the site/app-pool name and the public hostname (e.g. `rently.x1980.com`). | To publish the build and set the app-pool to "No Managed Code" (it's self-contained). |
| 3 | Confirmation the app pool runs as a user that can write the app's `App_Data` folder. | First-run writes a one-time setup token there (`App_Data/setup-token.txt`). |

**Status 15 Dec 2026 — DEPLOYED. Nothing further needed from the server team.**

- **Database — DONE.** The production database is on `144.91.105.186` (connection string from `appsettings.Production.json`). Upgrade scripts 005–010 were applied on 15 Dec; `dbo.SchemaVersions` is now at **10**.
- **Website files — DONE.** The Phase 2 build was uploaded on 15 Dec over FTPS to `144.91.105.186` (`/rently.x1980.com/`). Procedure used: upload `app_offline.htm` → upload the published build (936 files) → delete `app_offline.htm`. The server's `appsettings.json`, `appsettings.Production.json` and `App_Data/` were left untouched. Verified live: `https://rently.x1980.com` returns 200 on the new build, `Server`/`X-Powered-By` headers are gone (F-14), the currency switch renders and USD prices convert.
- **Second deploy 15 Dec (afternoon):** scripts 009 (repairs Arabic/Unicode seed text that 005–008 had stored garbled because sqlcmd was run without `-f 65001`) and 010 (markets: a customer's country sets the currency they see/pay in and the tax rate; `TaxRates.CurrencyCode`, `Bookings.ChargeCurrency/ChargeFxRate/TaxCountry`, `Payments.ChargeCurrency/ChargeAmount`) applied; `dbo.SchemaVersions` is now **10**. Build re-deployed (only changed files). **Always run upgrade scripts with `sqlcmd -f 65001`** (they now carry a UTF-8 BOM).
- **Fourth deploy 15 Dec (night):** script 012 (bank code column; schema **12**) and a build where the operating country drives time zone, region label, ID document, phone dial code and bank account style, with one money format across the product.
- **Third deploy 15 Dec (evening):** script 011 (Bangladesh/BDT, India GST 18%; schema **11**) and a build in which the admin picks the **platform currency** on Settings → General (see section 5). Only changed files uploaded.
- **FTP notes for next time:** the FTP service on `144.91.105.186` requires explicit TLS (plain FTP answers `503 Use AUTH first`), so connect with FTPS (e.g. `curl --ssl-reqd` or FileZilla "Require explicit FTP over TLS"). The FTP root also lists other sites' folders — only `rently.x1980.com` is ours; never touch the others.

---

## 2. Database setup

Run, in order, against the production database (scripts are in `Database/`):

1. `Database/CreateDatabase.sql` — only if the database doesn't exist yet. (See `DATABASE-SETUP.md`.)
2. `Database/Schema/01-Tables.sql` — full schema (fresh install), then the rest of `Schema/`.
3. `Database/Seed/01-Seed.sql` and `Database/Seed/02-Arabic.sql` — reference data (categories, settings, notification templates, emirates, currencies, tax rates).

**If you are upgrading an existing database** (not a fresh install), run the new upgrade scripts in `Database/UpgradeScripts/` in numeric order. They are all idempotent (safe to run more than once):

- `005-refund-policy.sql` — richer refund-policy CMS page.
- `006-emirates-table.sql` — `dbo.Emirates` table + seed.
- `007-reschedule.sql` — adds `Bookings.RescheduleCount` / `RescheduledUtc` + 6 notification templates.
- `008-multicurrency-tax.sql` — adds `dbo.Currencies` and `dbo.TaxRates` (+ seeds), and the `pricing.operatingCountry` setting.

(Scripts 003 and 004 are the earlier listing-status and case-reply templates, already applied to production on 6 and 12 Nov. Each script records its number in `dbo.SchemaVersions`; after 008 the version is 8.)

All four were run clean against our local database on 4 Dec 2026.

---

## 3. Application configuration (production)

Set these (environment variables or `appsettings.Production.json` **on the server only** — never commit it):

| Setting | Value | Notes |
|---------|-------|-------|
| `ASPNETCORE_ENVIRONMENT` | `Production` | Turns off the demo-login panel and dev conveniences. |
| `ConnectionStrings:Rently` | your SQL connection string | From §1. Use an encrypted/least-privilege login. |
| `Rently:ShowDemoLogins` | `false` (or unset) | Demo logins must not show in production. |

`web.config` (already in the repo root of the web project) strips the `Server` and `X-Powered-By` headers; keep it. Kestrel is also configured with `AddServerHeader=false`. Confirm IIS `requestFiltering removeServerHeader="true"` is honoured on your IIS version.

HTTPS: terminate TLS at IIS as usual and bind the hostname. The app sets secure cookies automatically when the request is HTTPS.

---

## 4. Stubs — leave as sandbox until the client has accounts

These are built and configurable from **Admin → Settings**, but need provider accounts the client doesn't have yet. The site works fully without them:

- **Payments** (Settings → Payment gateway): leave **Mode = Sandbox**. Sandbox simulates payment success/refunds without contacting Stripe and is clearly labelled to customers. When the client has a Stripe account, enter the publishable key, secret key and webhook signing secret and switch to Test, then Live. Webhook URL: `https://<host>/payments/webhook/stripe`.
- **Email** (Settings → Email): SMTP is off by default; outgoing email is logged as "Skipped" in the delivery log. Enter SMTP host/credentials and turn it on when ready. There's a "Send test email" button.
- **SMS** (Settings → SMS): generic HTTP JSON gateway; off by default. "Send test SMS" button.
- **Integrations** (Settings → Integrations): WhatsApp Cloud API, Maps, reCAPTCHA, Analytics — all optional and off until keys are added. A status panel shows what's configured, and WhatsApp has a live test-send.
  - **Note for you:** if the client later enables **Analytics or Maps that load a remote script**, the site's Content-Security-Policy (`script-src 'self'`) will block it. You'll need to add the provider's script origin to the CSP in `Security/Middleware.cs` (or its config) at that time. Nothing to do now.

---

## 5. Currency & tax (new in Phase 2)

- **Platform currency** is chosen in **Settings → General → Platform currency** (AED, USD, INR, QAR, SAR, OMR, BDT, BHD, KWD, EUR, GBP). Listing prices, the ledger, commission, payouts and reports are kept in it. Changing it re-expresses every exchange rate against the new currency and is audited; stored amounts are **not** converted (set it before listings/bookings exist). The old currency dropdown on that page was a dead field that only offered AED; it is now the real control.
- **Operating country** is on the same page (and on Countries & tax): its tax rate and currency apply to visitors who have not chosen a country.
- **Countries & tax** (`Settings → Countries & tax`): each country has its own tax % and currency. A customer who picks a country sees, books and is charged in that currency with that tax rate; the booking stores the charge currency, the rate used and the tax country. Exchange rates are manual, under **Settings → Currencies** (always "platform currency per unit").
- Script **011** adds Bangladesh/BDT and sets India to 18% GST (where it was 0); `dbo.SchemaVersions` becomes **11**. Run it with `sqlcmd -f 65001`.
- **Country profile** (`Rently/Infrastructure/CountryProfiles.cs`): the operating country also sets the default **time zone** (admin can still pick any of 22 zones on General), the phone **dial code** used to normalise local numbers, what a first-level region is called (**Emirate / State / Governorate / Division…**, everywhere the old "Emirate" label was), the **identity document** name (Emirates ID / Aadhaar card / driver's license…), and whether members give an **IBAN** or an **account number + routing/IFSC code**. Script **012** adds `BankCode` to `MemberPayoutAccounts` and `MemberApplications`; schema **12**.
- **One money format everywhere**: `Fmt.Money` now uses the currency's symbol and precision (AED 120.00, $ 32.70, ₹ 700.00) so the admin panel, member/customer portals, emails, PDFs and charts all match the shopfront.

---

## 6. First run

1. Start the site. On first run with an empty database it writes `App_Data/setup-token.txt` and logs a warning pointing to `/setup`.
2. Open `https://<host>/setup`, enter the token, and create the first super-admin account.
3. Log in at `/admin`, review Settings (branding/theme, pricing, locations), and you're live.

Background jobs (reminders, reservation expiry, notification dispatch, return-status updates) run automatically inside the app — no separate scheduler or cron needed.

---

## 7. Do NOT

- Do not commit `appsettings.Production.json` or any secrets to the repo or ship them in a zip.
- Do not read or modify other sites on the shared server.
- Keep the demo-login panel off in production.
