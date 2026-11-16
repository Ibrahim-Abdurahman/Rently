# Rently — UAE's Rental Marketplace

Rently is a peer-to-peer and first-party rental marketplace for the UAE. Customers rent cameras, tools, camping kits,
party gear and more from **verified members** and from **Rently's own inventory**. Members earn from what they own;
Rently takes a commission (5% by default) on member-owned rentals and keeps the revenue from its own items.

This repository is the complete application: public website, customer portal, member portal and admin panel, built on
.NET 10 MVC with SQL Server, implementing the approved Rently HTML design.

**Languages:** the public website, customer portal and member portal are available in **English and Arabic** (full right-to-left layout, Arabic font, language switcher on every page; emails, SMS and in-app notifications follow each user's chosen language). The admin panel is English only; admins enter the Arabic versions of categories, website content and notification templates.

## Quick start (Windows)

1. Install the **.NET 10 SDK** and **SQL Server 2019+**.
2. Create the database: run `Database/Install.sql` in SSMS (SQLCMD mode) after replacing the placeholder password in
   `Database/CreateDatabase.sql` — details in `Documentation/DATABASE-SETUP.md`.
3. Check the connection string in `Rently/appsettings.json` (or set it with user secrets — `Documentation/SETUP.md`).
4. Double-click **`START-RENTLY.bat`**.
5. Open `https://localhost:5001/setup`, enter the one-time code from `Rently/App_Data/setup-token.txt` and create the
   first administrator. There is no default admin password.
6. Sign in at `/admin/login` and configure Admin → Settings (payments start in clearly labelled **Sandbox** mode).

## What's inside

| Area | Highlights |
|---|---|
| Public website | Home (CMS-driven sections, banners, featured items), browse with filters and date availability, categories, item pages with live price quote and availability calendar, member profiles, CMS pages, help/FAQ, contact, sitemap/robots |
| Accounts | Registration, login with lockout, email verification, mobile OTP, password reset, server-side sessions, secure logout |
| Customer portal | Bookings with timeline, cancellation with policy refund preview, pickup/return confirmation, extensions, issues, claims, reviews, messages, payments, refunds and deposits, ID verification, security and notification settings, member application |
| Member portal | Listings with photos, specs, extra charges and availability blocks; pickup locations; booking requests, handovers, returns, claims; extensions; earnings, statements, payouts, bank account; reviews and replies; messages |
| Admin panel | Dashboard, users and ID verification, member applications, staff, roles and permissions, categories, listings and approvals, Rently inventory and maintenance, locations, bookings and operations, extensions, disputes, support cases, payments, refunds, deposits, commission, earnings, payouts, reviews, messages, notifications and templates, website content, 37 reports, 22 settings pages, audit and security logs, backup and system information |
| Engine | Availability with checkout holds and a per-listing lock against double booking; booking state machine; Stripe Checkout with signed webhooks; refunds; deposits as liabilities; commission ledger; earnings and payouts; late fees; background jobs; email/SMS/in-app notifications |

## Technology

.NET 10 · ASP.NET Core MVC + Razor · SQL Server · ADO.NET (`Microsoft.Data.SqlClient`, parameterised SQL only — no EF, no Dapper) ·
cookie authentication · BCrypt.Net-Next · Serilog · QuestPDF · QRCoder · Bootstrap 5 · Chart.js.

## Repository layout

```
Rently.sln
Rently/                 the web application
  Areas/Customer|Member|Admin   portal controllers and views
  Controllers/          public site, account, checkout, webhooks, setup, files, errors
  Data/                 Db gateway (ADO.NET) and list/paging engine
  Services/             booking, finance, payments (Stripe), disputes, notifications, PDFs, exports, reports, settings
  Security/             auth, sessions, permissions, middleware, sanitizer, secret protection
  Infrastructure/       settings catalog, UI helpers, navigation, view components
  Views/                shared layouts and public views
  wwwroot/              CSS, JS, fonts, images, vendor libraries
Database/               CreateDatabase.sql, Schema/, Seed/, UpgradeScripts/, Install.sql
Tests/Rently.Tests      unit tests (no database needed)
Tests/Rently.IntegrationTests   database tests (need a test SQL Server database)
Documentation/          setup, database, IIS deployment, security, QA, security review, coverage, changelog
START-RENTLY.bat
```

## Tests

```
dotnet test Rently.sln                                   # unit tests
set RENTLY_TEST_CONNECTION=Server=.;Database=RentlyTest;Trusted_Connection=True;TrustServerCertificate=True
dotnet test Tests/Rently.IntegrationTests                # database workflow tests (use a TEST database)
```

## Documentation

* `Documentation/SETUP.md` – local setup and first run
* `Documentation/DATABASE-SETUP.md` – scripts, permissions, backups
* `Documentation/DEPLOYMENT-IIS.md` – production on IIS
* `Documentation/SECURITY.md` – security design and operator checklist
* `Documentation/SECURITY-REPORT.md` – security review performed and its limits
* `Documentation/QA-REPORT.md` – what was built, tested and verified, and how
* `Documentation/TEST-REPORT.md` – automated test results
* `Documentation/UAT-REPORT.md` – user acceptance test, defects found and fixed, demo data and logins
* `Tests/Rently.Uat/README.md` – re-running the UAT and recreating the demo data
* `Documentation/FEATURE-COVERAGE-REPORT.md` – every requirement and its status
* `Documentation/CHANGELOG.md`

## Build verification status

See `Documentation/QA-REPORT.md` for exactly what was verified in the build environment and what must be verified on
your machine (in particular the first run against SQL Server).
