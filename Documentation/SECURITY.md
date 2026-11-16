# Rently — security design and operating guide

This describes how Rently protects accounts, money and data, and what operators must do. It is not a claim that the
application is free of vulnerabilities: no software is. Re-assess after every change and before going live
(see `SECURITY-REPORT.md` for the review performed and its limits).

## Authentication and sessions

* Two separate cookie schemes: customers/members (`rently.auth`, path `/`) and staff (`rently.admin`, path `/admin`,
  SameSite=Strict). Both are HttpOnly, Secure (outside Development) and never readable by JavaScript.
* The cookie only points to a **server-side session** (`UserSessions`). On every request the session is checked for
  revocation, absolute expiry, idle timeout (Admin → Settings → Security), account status, role change and security
  stamp. Logout, password change/reset, suspension and blocking revoke sessions immediately, so a copied cookie stops
  working.
* All authenticated responses send `Cache-Control: no-store`, and the browser's back/forward cache is reloaded, so
  pressing Back after logout does not show account pages.
* Passwords are hashed with BCrypt (work factor 12). Policy (length, character classes, common-password list,
  no email name) is configurable; first-admin setup always requires 12+ characters with all classes.
* Login lockout after N failed attempts for M minutes (settings), plus an IP rate limit on all auth endpoints.
  Failed and successful logins are recorded (`LoginAttempts`, `SecurityEvents`). Login errors never reveal whether an
  email exists; password reset always shows the same message.
* Reset, verification and OTP tokens are random 256-bit values stored only as SHA-256 hashes, single-use and short-lived.
* Staff passwords expire (setting), new staff are invited to set their own password, and an optional admin IP
  allow-list is available.
* **No default administrator.** The first Super Admin is created at `/setup` with a one-time code from
  `App_Data/setup-token.txt`; `/setup` is closed afterwards.

## Authorisation

* Customer, Member and Staff policies on every area; every admin action has a server-side
  `[RequirePermission("Module.Action")]` check. Hiding menu items is cosmetic only.
* Roles × permissions are editable; roles can be restricted from financial or sensitive modules.
* Every customer/member query is filtered by the signed-in user's id (no access to other people's bookings by
  changing an id in the URL). Private files are served only to their owner, the other party of the related booking,
  or staff with the matching permission, and each access is audited.

## Input, output and requests

* SQL: ADO.NET with parameters everywhere; dynamic sorting/filtering only from allow-lists. No string-built SQL from input.
* XSS: Razor encodes all output. CMS HTML is passed through an allow-list sanitizer on save and on render.
  Strict Content-Security-Policy (`script-src 'self'`, no inline scripts, `frame-ancestors 'none'`).
* CSRF: anti-forgery validation on every POST (global filter). No state change uses GET. The Stripe webhook is the only
  exempt endpoint and is authenticated by its HMAC signature.
* Open redirects: return URLs must be local.
* Security headers: CSP, X-Content-Type-Options, X-Frame-Options, Referrer-Policy, Permissions-Policy, COOP, HSTS
  (outside Development).
* Errors show friendly pages; stack traces and SQL errors go only to the log.
* No operating-system commands are executed and no user input is passed to a process.

## Uploads

* Only JPEG, PNG, WEBP (and PDF for documents/evidence); type is decided by the file's magic bytes, not its name or
  the browser's content type. Files containing HTML/script markers (or PDF JavaScript/launch actions) are rejected.
* Random GUID file names, stored outside `wwwroot` with a `.bin` extension, served through a controller with
  `nosniff`. Size limit from settings.
* Not done: image re-encoding / metadata stripping and antivirus scanning (no imaging or AV library is included).
  Put an AV scanner on the uploads folder in production.

## Payments and money

* Stripe Checkout (hosted page) — Rently never sees card numbers.
* A payment is marked successful **only** from a signature-verified webhook (HMAC-SHA256, 5-minute tolerance,
  de-duplicated by event id) or a server-to-server session lookup — never from the browser redirect. Amount and
  currency are checked against the stored payment.
* Bookings use a per-listing application lock and an overlap check inside a transaction, with a short checkout hold,
  so the same dates cannot be confirmed twice; a late payment for dates that were taken is refunded automatically.
* Refunds use Stripe idempotency keys; refunds above a threshold need a second staff approver.
* Deposits are tracked separately as liabilities. Commission, deposit and audit ledgers are append-only (database triggers).
* Sandbox mode simulates payments without contacting Stripe and is labelled on every page and receipt.

## Secrets

* No credentials in source code or the ZIP. `appsettings.json` contains only a local Windows-auth connection string;
  production values go in environment variables or user secrets.
* Stripe, SMTP and SMS secrets are entered in Admin → Settings, encrypted with ASP.NET Core Data Protection, never
  sent back to the browser (masked as "set"), and decrypted only at the moment of use.
* Member IBANs are encrypted the same way; only the last 4 digits are shown. Full IBANs are decrypted only for the
  payout bank-batch export, which is permission-checked and audited. ID numbers are stored as a hash + last 4.

## Auditing and monitoring

* `AuditLogs` (append-only) records who did what, when, from which IP, with old and new values, for admin actions,
  settings changes, money movements, exports and private-file access.
* `SecurityEvents` records failed logins, access denials, invalid webhook signatures and payment amount mismatches.
* Serilog writes daily log files (30 days).

## Operator checklist

- [ ] HTTPS certificate and `AllowedHosts` set; HTTP redirects to HTTPS.
- [ ] Connection string and paths in environment variables, not in files.
- [ ] Least-privilege SQL login (`rently_app`), not `sa` or `db_owner`.
- [ ] Data-protection keys folder backed up and restricted to the app pool identity.
- [ ] Antivirus scanning on the uploads folder.
- [ ] Stripe webhook secret set; mode moved Sandbox → Test → Live only after an end-to-end test.
- [ ] SMTP with TLS; SPF/DKIM/DMARC on the sending domain.
- [ ] Admin IP allow-list considered; staff accounts reviewed quarterly.
- [ ] Dependency check before each release: `dotnet list package --vulnerable --include-transitive`.
- [ ] Penetration test before launch.
