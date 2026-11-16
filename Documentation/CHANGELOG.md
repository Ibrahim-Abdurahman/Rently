# Changelog

## 1.1.1 — 6 November 2026 (UAT fixes)

Found during code review and a full user-acceptance test (see `UAT-REPORT.md`).

### Fixed – money
* A payment that arrives after the booking was cancelled or expired (or a second payment for the same booking/extension) is now refunded in full automatically instead of being kept with no booking.
* Checkout bookings expire only once their Stripe session can no longer be paid.
* Resolving a claim can no longer leave a renter refund behind if the deposit step fails, and a second "resolve" can't refund twice.
* Two simultaneous claims on one booking can no longer both be opened; the claim window after completion is the configured value (it was doubled).

### Fixed – behaviour
* Become a member: IBAN and ID number keep what was typed after an error; the IBAN placeholder no longer looks like a filled-in value; a wrong IBAN checksum gets its own message.
* Portal sidebars no longer highlight "Dashboard" on pages without their own menu item.
* Customer booking page: the claim form shows only inside the claim window; the pickup form shows from 12 hours before pickup (with a note before that).
* Member portal: editing someone else's location shows a message instead of a server error; deleting the default location promotes another; deciding an extension from the booking page returns to the booking; empty file fields no longer break claims/evidence; no conversation can be started on an unpaid booking.
* Admin: booking cancellation requires a reason; reinstating a member only re-publishes listings hidden by the suspension; maintenance requires a start date; hiding/suspending a listing sends its own notification (`listing.status_changed`, upgrade script 003); CMS page errors keep system-page protection and history; notes/posts on missing records return Not found; pending reviews can be published from the list; `/admin/refunds/new` without a booking explains where to start.
* Registration validates the emirate against the configured list; extension payment redirects are host-checked like checkout.

### Security
* Admin dashboard shows revenue, deposit, payout and audit figures only to roles that may view those modules.
* Creating roles needs `Roles.Create`; creating banners, promotions, FAQs and footer links needs `Cms.Create`.
* Staff exports fail closed when an action has no permission attribute; exports are audited under their real module.
* `System.Security.Cryptography.Pkcs` pinned to 10.0.14 (known vulnerabilities in the 9.0.4 version pulled in by SqlClient).

### Added
* Development-only "Demo accounts" panel on the login pages (from `Rently:DemoLogins` in `appsettings.Development.json`, never published).
* Integration tests: payment after renter cancellation is refunded; simultaneous claims open only one dispute.

## 1.1.0 — 5 November 2026

### Added
* **Arabic** for the public website, customer portal and member portal: full right-to-left layout (Bootstrap RTL + Rently RTL styles), IBM Plex Sans Arabic font, English/العربية switcher on every page, choice remembered in a cookie and on the user's profile, Arabic dates.
* Arabic server messages (validation, booking, payment and account errors) and Arabic emails, SMS and in-app notifications based on each user's preferred language.
* Arabic content fields in the admin panel (categories, subcategories, website pages, homepage sections, banners, FAQ, footer links) and a language option on notification templates. The admin panel itself stays English.
* `Database/Seed/02-Arabic.sql` (Arabic content) and `Database/UpgradeScripts/002-arabic.sql`.

## 1.0.0 — 4 November 2026

First complete application build, implementing the Rently UI prototype as a working .NET 10 MVC application.

### Added
* **Platform**: .NET 10 MVC (Razor) with Areas for Customer, Member and Admin; SQL Server via ADO.NET
  (`Microsoft.Data.SqlClient`, parameterised SQL only); Serilog; QuestPDF; QRCoder; BCrypt.
* **Database**: 89 tables, indexes, append-only triggers for audit and financial ledgers, reference seed data
  (no demo users or listings), install script.
* **Security**: separate user/staff cookies backed by server-side sessions; idle/absolute timeouts; lockout and rate
  limits; global CSRF validation; strict CSP; security headers; no-cache for signed-in pages; permission-based admin
  authorisation; encrypted secrets and IBANs; private file serving with audit; first-run setup with a one-time code
  (no default admin password).
* **Booking engine**: quotes (daily/weekly/monthly, long-rental discounts, promo codes, extra charges, service fee,
  VAT, separate deposit); checkout holds; per-listing application lock against double booking; owner approval or
  instant booking; state machine with full history; handover confirmations with condition notes; extensions;
  return-due/overdue tracking with late fees; customer and owner cancellations with policy-based refunds.
* **Payments**: Stripe Checkout via HTTPS (no SDK) with signed-webhook confirmation, server-side session lookup,
  idempotent refunds, and a clearly labelled Sandbox mode.
* **Finance**: 5% default commission (changeable, per-booking snapshot); member earnings lifecycle; Rently-owned
  revenue allocation; deposits as liabilities with deductions via claims; payouts with approval and bank references;
  refunds with second approval above a threshold; receipts and statements as PDF.
* **Community**: messaging with contact masking before confirmation; reviews both ways with responses; disputes with
  evidence and decisions; notifications (in-app, email via SMTP, SMS via HTTP gateway) from editable templates with
  an outbox and retries.
* **Admin**: dashboard, users, ID verification, member applications, members, staff, roles/permissions, categories,
  listings and approvals, Rently inventory and maintenance, locations, bookings, pickups/returns/late returns,
  extensions, support cases, disputes, payments, refunds, deposits, commission, earnings, payouts, reviews,
  messages, notifications and templates, website content (pages, sections, banners, featured, promotions, FAQ,
  footer), 38 reports with CSV/Excel/PDF export, settings, audit logs, security events, backup and system information.
* **Operations**: background jobs every minute; `START-RENTLY.bat`; setup, database, IIS deployment and security guides.

### Known limitations
See `FEATURE-COVERAGE-REPORT.md` (Partially Implemented / Not Implemented / Requires External Credentials).
