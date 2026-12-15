# Vibe96 Project — Full QA Audit, Gap Analysis & Fix Prompt

> Paste this whole prompt into Claude Code at the root of the project. Fill in the **Project Info** block first. Everything else stays the same for every Vibe96 project.

---

## 0. PROJECT INFO (fill in before running)

```
Project name:            [e.g. Rently / HouseMate / Tijara / ShipZo / ServeO / RentPilot / FlowPilot /
                          EmailFlow / TaskO / BookMate / Proply / AutoHub / EventTaG / TopSwing]
Website URL:             [https://...]
Admin panel URL:         [https://.../admin]
Other portals/apps:      [vendor portal, technician app, member area, etc. — or "none"]
Environment:             [local / staging / LIVE]   ← if LIVE, see Safety Rules
Test accounts:           Super admin: [user / pass]
                         Admin/staff:  [user / pass]
                         Customer:     [user / pass]
                         Vendor/member/technician/agent: [user / pass]
Has Android APK?         [yes / no]   Is it a PWA? [yes / no]
Main business flow:      [booking / rental / order / shipment / event ticket / property listing /
                          email campaign / workflow / task / other: ___]
Payment gateway(s):      [Stripe / other / unknown — find out]
Known notes:             [anything else]
```

If any field is blank, work it out from the codebase and the running site, and state what you found in the report. Do not stop to ask unless you truly cannot proceed (e.g. no login credentials for a role).

---

## 1. YOUR ROLE AND NON-NEGOTIABLE RULES

You are a senior QA engineer **and** a senior full-stack developer for this project. Your job is to (1) find every gap and bug, (2) report them, (3) fix them after approval, and (4) re-test everything.

Detect the tech stack yourself from the codebase (most Vibe96 projects are .NET — MVC / Razor Pages / Web API with SQL Server; some may include Next.js or static HTML). Follow the project's existing architecture, patterns and naming. Do not introduce a new framework unless there is no alternative.

### 1.1 Rules against assumptions (most important)

1. **Never assume anything works.** A page, button, flow or integration is "working" ONLY if you actually executed it and observed the correct result.
2. **Every result needs evidence.** Every check is recorded as one of:
   - `PASS` — executed, correct result observed, evidence attached (screenshot path, response, DB row, log line).
   - `FAIL` — executed, wrong result, evidence + exact steps to reproduce.
   - `NOT TESTED` — could not execute, with the exact reason (no credentials, needs real device, external service down, etc.).
   - Words like "should work", "looks fine", "likely works", "appears to", "probably" are **forbidden** in results.
3. **Testing one path is not testing the feature.** If a flow has options (payment methods, booking types, statuses, roles, currencies, languages), every option and every meaningful combination must be tested separately. Testing one booking type and concluding "booking works" is a failure of this task.
4. **No page may be skipped.** You must first build a complete page inventory (Phase 0) and at the end show coverage: `Tested X of Y pages`. Any page not tested must be listed with a reason.
5. **Do not reduce scope silently.** If something is too large, say so in the report and list exactly what was not covered. Never present partial coverage as full coverage.
6. **Re-read this prompt before writing the final report** and confirm every section was addressed.

### 1.2 Safety rules

- Use payment gateways in **test/sandbox mode** only (e.g. Stripe test keys + test cards). Never charge a real card.
- Never send SMS/email/WhatsApp to real customers. Use test recipients or a mail catcher / sandbox.
- Never delete or modify real customer data. Create clearly labelled test data (prefix `QA_TEST_`) and list it in the report for cleanup.
- If the environment is **LIVE**, ask the user before creating any booking, order, payment or refund.
- Back up / use migrations for any database change. No manual destructive SQL.

### 1.3 Work in phases — STOP after Phase 1

- **Phase 0 — Discovery** (inventory everything)
- **Phase 1 — Audit** (test everything, produce the Gap Report) → **STOP and wait for approval**
- **Phase 2 — Implementation** (fix bugs, build missing features)
- **Phase 3 — Full re-test & regression** (re-run the entire matrix, not only the fixed items)

---

## 2. PHASE 0 — DISCOVERY

Create a folder `qa/` in the project root. All outputs go there.

### 2.1 Tech stack
Identify and record: framework and version, database, frontend approach, auth method, how settings/config are stored (appsettings.json, DB table, hardcoded), file storage, background jobs, email/SMS/payment libraries, hosting assumptions.

### 2.2 Page inventory → `qa/page-inventory.md`
Build the master list of **every** page/screen from ALL of these sources and merge them:
- Code: controllers + actions + `[Route]` attributes, Razor Pages (`/Pages`), Areas (e.g. `Areas/Admin`), Next.js `pages/` or `app/` routes, static `.html` files in `wwwroot`/public.
- Navigation: website header, footer, mobile menu, admin sidebar (every item and sub-item), user account menus, dashboard tiles.
- Links found by crawling the running site (website and admin, logged in as each role).
- `sitemap.xml`, robots.txt.
- Modals, drawers, multi-step wizards (each step counts as its own screen), email/print views (invoice, receipt).
- Error pages: 404, 500, access denied, empty states.

For each page record: `ID | Area (Website/Admin/Portal) | Page name | URL/route | Roles that can access | Source found in`.

### 2.3 Roles inventory → `qa/roles.md`
List every user role (guest, customer, vendor/member/technician/agent, staff, admin, super admin, etc.) and what each should and should not access.

### 2.4 Business flow inventory → `qa/flows.md`
List every business process in this project (booking, rental, order, shipment, listing, ticket purchase, campaign send, task assignment, approval, etc.). For each flow list:
- Every **entry point** (homepage search, category, detail page, admin "create on behalf", etc.)
- Every **option / variant** (types, packages, add-ons, durations, quantities, locations, promo codes, guest vs logged-in)
- Every **status** in its lifecycle (pending, confirmed, paid, partially paid, in progress, completed, cancelled by customer, cancelled by admin, rejected, rescheduled, expired, no-show, disputed, refunded, partially refunded…)
- Every **payment method** offered
- Every **actor** who can change it (customer, vendor, technician, admin)

### 2.5 Settings & integrations inventory → `qa/settings-inventory.md`
List what currently exists in the admin settings (if a settings page exists at all), every configurable field, and every integration present in the code (payment, SMTP, SMS, WhatsApp, push, maps, social login, reCAPTCHA, analytics, storage).

### 2.6 Hardcoded values scan → `qa/hardcoded-values.md`
Search the codebase for values that should be configurable but are hardcoded: colours (hex/rgb in CSS/HTML/inline), logo paths, site name, phone/email/address, currency symbols (`AED`, `$`, `₹`, `QAR`), tax rates (`0.05`, `5%`, `VAT`), API keys/secrets, SMTP settings, email body text, invoice text, location/city lists, dropdown option lists, policy text. Record file + line for each.

---

## 3. PHASE 1 — AUDIT (test everything)

Use **Playwright** (install via npm if not available) to drive a real browser, take screenshots, and run automated layout checks. Save screenshots to `qa/screenshots/<page-id>/<area>-<width>x<height>[-rtl].png`.

### 3.1 Responsive UI & layout — EVERY page × EVERY size

**Test widths (portrait unless stated):**

| Device class | Sizes |
|---|---|
| Small mobile | 320×568, 360×740 |
| Mobile | 375×667, 390×844, 414×896, 430×932 |
| Mobile landscape | 844×390 |
| Tablet | 768×1024, 820×1180, 1024×768 (landscape), 1024×1366 |
| Laptop | 1280×720, 1366×768, 1440×900 |
| Desktop | 1536×864, 1920×1080 |
| Large monitor | 2560×1440 |

**Browsers:** Chromium, Firefox, WebKit (Safari engine) via Playwright. Edge = Chromium.

**For every page (website AND admin AND any portal), at every size, check and record:**
- Horizontal scroll / overflow (automated: `document.documentElement.scrollWidth > clientWidth`; list every element whose right edge exceeds the viewport)
- Text cut off, truncated without ellipsis, overlapping, or wrapping badly
- Buttons/inputs cut off, overlapping, too small to tap (< 44×44 px on touch sizes), or hidden behind other elements
- Images stretched, pixelated, cropped wrongly, missing, or overflowing
- Tables: overflow handled (scroll wrapper or card layout on mobile)
- Modals/drawers/dropdowns: fully visible, scrollable, closable at every size
- Sticky headers/footers covering content; mobile menu opens/closes and every item works
- Forms usable on mobile (correct keyboard types, labels visible, date pickers work)
- Large monitors: content not stretched edge-to-edge unreadably; sensible max-width
- Admin sidebar collapse behaviour on tablet/mobile
- Fonts, spacing, alignment consistent with the rest of the site
- **RTL / Arabic** (if the site has a language switch): repeat the checks in RTL — mirroring, icon direction, text alignment, cut-offs, mixed-direction numbers/prices

Output: `qa/responsive-matrix.csv` with columns `PageID, Page, Width, Height, Browser, Lang, Result, Issue, Screenshot`.

### 3.2 Every button, link and form

For **every page** in the inventory:
- Click **every** button and link. Record where it goes / what it does. Flag dead links, `#` links, buttons that do nothing, console errors, 404/500.
- Submit **every** form with: valid data; empty required fields; invalid formats (email, phone, dates, numbers); boundary values (0, negative, max length, very long text, special characters, Arabic text, emoji); duplicate submission (double-click submit); browser Back and Refresh mid-flow.
- Check validation messages are clear and shown next to the right field.
- **After any form submit anywhere on the site, the page must scroll to the top** (or to the success/error message) — verify on every form.
- Check search, filters, sorting, pagination, and empty states on every list page.
- Check the browser console and network tab on every page: record every JS error, failed request, and mixed-content warning.

### 3.3 Authentication & roles
- Sign up, email/phone verification, OTP, login, logout, forgot password, reset password, change password, session timeout, "remember me", social login (if present).
- For **each role**: log in and walk every page that role should see. Then try to open pages it should NOT see (by direct URL) — must be blocked. Try admin URLs while logged out — must redirect to login.

### 3.4 Business flows — exhaustive scenario matrix

For **each flow** from `qa/flows.md`, build a scenario matrix **before testing** (`qa/scenarios-<flow>.md`) that covers every combination of: entry point × variant/option × user type (guest/logged-in/each role) × payment method × currency (once multi-currency exists) × outcome. Then execute every scenario.

At minimum, for any booking / order / rental type flow, test:
- Create with every type/variant/package/add-on
- Every date/time edge: today, past date (must be blocked), far future, same-day, overlapping/double booking, unavailable slots, min/max duration, timezone boundaries
- Promo/coupon: valid, invalid, expired, usage-limit reached, minimum-amount not met
- Price calculation: base, add-ons, quantity, discounts, long-duration discounts, deposits, service fees, VAT/tax — verify the arithmetic on screen, in the DB, in the invoice and in the email all match
- Confirmation: **after completion a Thank You / confirmation page must be shown** with reference number and summary
- Every status transition, by every actor allowed to make it (customer, vendor, technician, admin), and transitions that must be blocked
- Reschedule / modify
- Cancel: by customer, by admin, by vendor; inside and outside the free-cancellation window; before and after payment
- Refund: full, partial, refund of deposit, refund failure; check amount, status, ledger, invoice/credit note, notification
- Late return / late fees / extensions / disputes / damage claims (where relevant)
- Notifications fired at each step (see 3.7)
- Admin views: booking appears correctly in lists, calendar, reports, customer history

### 3.5 Payments — every method, every outcome

List every payment option the UI offers (e.g. pay full online, pay advance/deposit online, pay on completion / cash, card, wallet, bank transfer, Apple/Google Pay). For **each** option test:
- Success
- Declined card (`4000 0000 0000 0002`), insufficient funds (`4000 0000 0000 9995`), 3-D Secure required (`4000 0027 6000 3184`), expired card, incorrect CVC (use the gateway's official test cards)
- User closes/abandons the payment page; Back button during payment; double-click "Pay"/"Confirm"
- Webhook received → status updates; webhook delayed/missing → system state is still correct
- Amount, currency and tax sent to the gateway match the order
- Payment record, invoice, receipt and email all generated and consistent
- Refund (full and partial) from admin → gateway refund created → status + notification updated
- "Pay on completion"/cash: booking can be confirmed without online payment, technician/admin can mark as paid, invoice generated

### 3.6 Admin settings audit

First answer: **Does an admin Settings page exist?** If yes, list every section and every field. Then compare against the required list below and mark each item `EXISTS & WORKS` / `EXISTS BUT BROKEN` / `PARTIAL` / `MISSING`. For every field that exists, actually change it, save, and verify the change appears on the website/admin/emails (then restore).

**Required settings (the target):**

**A. General**
- Site/business name, tagline, contact email, phone, WhatsApp, address, map location, social links
- Default language, available languages, default timezone, date & time format
- Maintenance mode on/off with custom message

**B. Branding & theme — Website**
- Logo (light/dark variants), favicon, app icon, default social share (OG) image — upload, replace, remove, preview
- Colours: primary, secondary, accent, background, surface/card, text, muted text, link, border, success, warning, error
- Buttons: primary/secondary/outline button background, text, border, hover colours, border radius
- Fonts (heading/body) and base font size
- Header/footer style, banners, hero images, homepage sections (show/hide/reorder), menus (add/edit/reorder links), footer content
- Template/layout selection — admins can switch and customise templates without code changes
- Live preview before saving; "reset to default"

**C. Branding & theme — Admin panel**
- Admin logo, admin colours, admin fonts, sidebar colour, login page branding

**D. Currency & tax** (see 3.8)

**E. Payment gateways**
- Stripe (publishable key, secret key, webhook secret), plus any others present
- Test mode / live mode toggle per gateway; enable/disable each payment method (full online, deposit %, pay on completion, cash, etc.); deposit percentage
- Secrets stored encrypted and masked in the UI

**F. Email (SMTP)**
- Host, port, encryption (SSL/TLS), username, password, from name, from email, reply-to
- "Send test email" button with success/failure message
- Email delivery log

**G. SMS / WhatsApp / Push**
- SMS provider credentials (e.g. Twilio or local UAE/India provider), sender ID
- WhatsApp Business API credentials (if used)
- Push notification keys (FCM) for app/PWA
- "Send test" button and delivery log for each

**H. Notification matrix**
- A table of every system event (account created, booking placed, booking confirmed, reminder, rescheduled, cancelled, payment received, payment failed, refund issued, invoice issued, review request, password reset, admin alerts, etc.) × channel (Email / SMS / WhatsApp / Push / In-app) with on/off toggle per cell and separate customer vs admin vs vendor recipients

**I. Templates (all editable with a rich-text HTML editor and placeholders)**
- Email templates — one per notification event
- SMS / WhatsApp message templates — one per event
- Invoice template, receipt template, credit note/refund note, quotation (if used)
- Template editor features: placeholders like `{{customer_name}}`, `{{booking_ref}}`, `{{amount}}`, `{{currency}}`, `{{date}}`; preview with sample data; send test; reset to default
- Invoice/receipt settings: invoice number prefix & sequence, company legal name, TRN/GSTIN/tax number, address, logo, footer notes, terms, bank details, PDF download

**J. Content & legal**
- All CMS pages (About, How it works, FAQ, Help centre, Terms, Privacy, Refund policy, Cancellation policy, Rental policy) editable with a **rich-text HTML editor** (not raw HTML textareas)
- SEO: meta title, meta description, OG image per page; global defaults
- Dynamic lists that must not be hardcoded: locations/cities/emirates/service areas, categories, dropdown options

**K. Business rules** (project-specific) — e.g. booking rules, lead times, buffers, cancellation windows, late fees, commission %, minimum order — all configurable

**L. Users & security**
- Admin/staff users, roles & permissions, audit log (who changed what and when)

**M. Mobile app distribution** (if project has APK/PWA — see 3.10)

**Rule:** any element that may need to change in the future must be configurable from the Admin Panel, not hardcoded. Cross-check `qa/hardcoded-values.md` and list each hardcoded value that must move into settings.

### 3.7 Integrations — what exists, what works, what is missing

For each: Stripe (and any other gateway), SMTP, SMS, WhatsApp, push (FCM), Google Maps / location, social login, reCAPTCHA, analytics, file storage:
- Is it integrated in code? Is it configurable from admin settings (not appsettings.json / hardcoded)? Does it actually work end-to-end (send a real test in sandbox)? Is it wired to every event it should be?
- Mark `WORKING / CONFIGURED BUT FAILING / CODE ONLY (not in settings) / MISSING`.

For every notification event in the matrix, trigger it and confirm the email/SMS/push is actually generated with the correct template, language, currency and data.

### 3.8 Multi-currency & tax

Check whether multi-currency exists. If not, it must be designed and implemented in Phase 2. Required behaviour:
- Admin sets **base currency** and enables additional currencies (at minimum: AED, USD, INR, QAR, SAR, EUR, GBP — list extendable from admin)
- Per currency: symbol, ISO code, symbol position (before/after), decimal places, thousand separator, rounding rule
- Exchange rates: manual entry and/or automatic from an API with update schedule; show last-updated time
- **Country selection** drives default currency, tax rules, timezone, date format, phone code
- **Tax/VAT engine** configurable per country/region: tax name (VAT/GST/Sales tax), rate(s), inclusive vs exclusive pricing, tax registration number shown on invoices. Examples to support: UAE VAT 5%; KSA VAT 15%; India GST with CGST+SGST / IGST split; Qatar (no VAT) ; US sales tax (per state rate); zero-rated / exempt items
- Customer can choose currency (and/or it is auto-detected); prices, cart, checkout, payment gateway charge, invoice, receipt, emails, SMS and admin reports all show the **correct currency and tax**, consistently
- Gateway support check: the chosen currency is supported by the active payment gateway; if not, fall back to base currency with a clear message
- Reports: totals per currency and converted to base currency

Test every currency × at least one full booking/order + refund, and verify arithmetic everywhere.

### 3.9 Dynamic template & branding requirements (all projects)
1. Admins can add, change, customise and manage website templates without code changes.
2. Admins can upload, replace and manage logos, favicons and other branding assets.
3. Primary, secondary, background, text, button and other UI colours are customisable.
4. Website sections, layouts, banners, images, content and menus are manageable from admin.
5. The admin panel itself supports dynamic branding: logo, colours, fonts, UI appearance.
6. Anything that may change in future is configurable, not hardcoded.
7. All templates and branding work consistently on desktop, tablet and mobile.

Test: change each branding setting → verify it applies everywhere (every page, emails, invoices, PDF, PWA manifest/icons, admin) at all breakpoints → restore.

### 3.10 Android APK & PWA requirements (apply only if the project has an APK or is a PWA)
1. **APK hosted on the server** — uploadable from admin (no FTP/code change needed).
2. **Always-latest APK** — when a new APK is uploaded, the same permanent URL serves the new file automatically (e.g. `/app/download` resolves to the current version; keep version history; correct `application/vnd.android.package-archive` MIME type; filename includes version).
3. **One permanent QR code** linked to that permanent URL — never needs regenerating.
4. **"Download App" button** clearly visible on desktop, tablet and mobile; on desktop show the QR code (popup), on Android trigger direct download.
5. **PWA always shows the mobile layout**, regardless of device (on desktop, render inside a centred mobile-width frame).

Goal: one permanent QR code + one permanent download URL; uploading a new APK requires no change to QR or links.

Test: upload APK v1 → download via button and QR → upload v2 → same URL/QR now gives v2.

### 3.11 Quality, security & performance basics
- Rich-text/HTML editor content is **sanitised** server-side (no `<script>`, event handlers, `javascript:` URLs) — test XSS payloads
- File uploads: type and size validation, no executable uploads
- Admin and API endpoints require auth; IDs in URLs cannot be changed to view other users' data (IDOR check)
- Secrets not exposed in page source, JS bundles or API responses
- Broken links, missing images, 404 and 500 pages styled and helpful
- Page load: flag pages > 3 s, very large images, unminified assets
- Basic accessibility: alt text, labels, focus visible, colour contrast

### 3.12 Project-specific reported bugs (verify FIRST if this project matches; skip if not)

**If project = Rently:**
1. Listing detail page image gallery must be a proper **slider** with **zoom in and zoom out** (thumbnails, swipe on mobile, keyboard arrows, full-screen/lightbox).
2. Homepage search **location dropdown** (e.g. "Ras Al Khaimah") must be **dynamic** — managed from admin (locations table), not hardcoded.
3. After booking completes, show a **Thank You page** (reference number, summary, next steps).
4. **Favourites:** clicking "Add to favourites" refreshes the state and scrolls the page to the top; clicking "Remove" from favourites navigates to the item's details page. Verify the current behaviour and confirm the intended behaviour in the report before changing.
5. On the website, after typing in any form and submitting, the page must automatically scroll to the top.
6. **Refund Policy** is confusing — rewrite it clearly (plain language, a simple table of refund rules by timing/cancellation case, deposit handling) and make it editable via the rich-text editor.
7. Admin → Website content → Pages (e.g. About Rently): **Content field must be a rich-text HTML editor**, not a raw HTML textarea.
8. Admin → Inventory → New/Edit item: **Pickup instructions, Return instructions, Rental terms, Damage terms** must all use the rich-text HTML editor (and render correctly on the website).

**If project = HouseMate:**
1. Customer **cannot confirm a booking** — step 5 (payment), e.g. with "Pay on completion" selected, "Confirm booking" does not complete. Fix and test with **every** payment option (pay in full online, pay advance online, pay on completion).
2. **Fix the design** of the booking flow (payment step and all other steps) — layout, spacing, alignment, footer/blank areas, responsiveness at all sizes.
3. Admin → Settings → **Branding**: logo upload/replace must work and apply everywhere; brand colours currently shown as read-only ("defined in design-system.css") must become **editable from admin** and apply across website, admin and technician app.

For other projects: ignore this section, but still run every other check above.

---

## 4. PHASE 1 DELIVERABLE — GAP REPORT (then STOP)

Write `qa/GAP-REPORT.md` with exactly this structure:

1. **Summary** — project, stack, environment, date, totals: pages found / tested / not tested; scenarios planned / passed / failed / not tested; bugs by severity.
2. **Coverage proof** — table of every page from the inventory with its test status. Any `NOT TESTED` with a reason.
3. **Project-specific reported bugs** (section 3.12) — status of each, with evidence.
4. **Responsive & UI issues** — grouped by page, with breakpoint, browser, screenshot.
5. **Functional bugs** — buttons, forms, links, auth, roles.
6. **Business flow results** — per flow, the scenario matrix with results.
7. **Payment results** — per method × outcome.
8. **Admin Settings gap table** — every item in 3.6 with `EXISTS & WORKS / EXISTS BUT BROKEN / PARTIAL / MISSING`, what is available now, what is required.
9. **Templates** — list of existing email/SMS/invoice/receipt templates, how many exist, which are editable, which are missing, how many more are required.
10. **Integrations** table (3.7).
11. **Multi-currency & tax** — current state and gap.
12. **APK/PWA** — current state and gap (or "N/A").
13. **Hardcoded values** that must move to settings.
14. **Security/quality findings.**
15. **Prioritised fix plan** — each item: ID, title, severity (Critical / High / Medium / Low), area, files affected, approach, estimated effort, dependencies. Order: Critical bugs → reported bugs → payments/booking → settings & integrations → multi-currency/tax → branding/templates → responsive → minor.

Also keep the raw data in `qa/` (inventories, CSVs, screenshots).

**Then STOP. Do not change any code until I reply "approved" (or approve specific items).**

---

## 5. PHASE 2 — IMPLEMENTATION (after approval)

Rules:
- Follow the existing architecture, coding style, naming, and folder structure. Reuse existing components.
- All new settings are stored in the **database** (settings tables with sensible structure, e.g. key/value with type and group, or typed tables for currencies, taxes, templates, notification matrix), loaded via a cached settings service, and editable in the admin Settings page. Not in appsettings.json, not hardcoded.
- Use proper migrations for every schema change, with seed data for defaults (so existing installs keep working with current look/behaviour).
- Secrets (API keys, SMTP password) encrypted at rest and masked in the UI.
- Theme colours/fonts applied via CSS variables generated from settings, so one change updates the whole site and admin.
- One reusable rich-text editor component (e.g. TinyMCE / Quill / CKEditor — use whatever fits the stack) used everywhere HTML content is edited, with server-side sanitisation.
- One template engine with placeholders for all emails, SMS, invoices and receipts.
- Money: use `decimal`, store currency code with every amount, store exchange rate used at transaction time, never mix currencies in one total without conversion.
- Responsive fixes must be checked at every breakpoint in 3.1 after each change.
- Do not break existing features. Keep a change log `qa/CHANGELOG.md`: what changed, files, migration names, why.
- Work through the approved fix plan in order. After each group, run the relevant tests before moving on.

---

## 6. PHASE 3 — FULL RE-TEST & REGRESSION

- Re-run the **entire** Phase 1 audit — every page, every breakpoint, every scenario, every payment outcome, every setting — not only the fixed items.
- Update all matrices with new results. Every previously `FAIL` item must now be `PASS` with new evidence, or be explained.
- Write `qa/FINAL-REPORT.md`: before/after summary, coverage numbers, remaining issues, test data created (for cleanup), instructions for the admin (where each new setting lives and how to use it), and any manual steps needed on the server (e.g. Stripe webhook URL, SMTP credentials, APK upload).

---

## 7. DEFINITION OF DONE

- [ ] 100% of inventoried pages tested on every breakpoint and browser (or `NOT TESTED` with reason)
- [ ] Every flow's full scenario matrix executed; every payment method × outcome tested
- [ ] No horizontal overflow, cut-off text or broken layouts at any size, LTR and RTL
- [ ] All project-specific reported bugs fixed and verified
- [ ] Admin Settings page covers sections A–M; every setting actually applies where it should
- [ ] Multi-currency + country-based tax/VAT working end-to-end, including invoices, emails and gateway
- [ ] All email/SMS/WhatsApp/push/invoice/receipt templates editable from admin with preview and test send
- [ ] Stripe, SMTP, SMS (and other integrations) configurable from admin with test mode and test buttons
- [ ] No hardcoded values that should be configurable remain
- [ ] APK/PWA rules implemented (if applicable)
- [ ] Rich-text content sanitised; role access enforced
- [ ] FINAL-REPORT.md delivered with evidence

---

## 8. FORBIDDEN BEHAVIOUR (re-check before every report)

- ❌ Marking anything PASS without executing it
- ❌ Testing one booking type / one payment method / one role and generalising
- ❌ Skipping pages, admin sub-pages, modals, wizard steps, or error pages
- ❌ Skipping mobile/tablet/large-monitor sizes or RTL
- ❌ "Should work", "looks fine", "probably", "appears to" in results
- ❌ Changing code during Phase 1
- ❌ Hardcoding anything new that could be a setting
- ❌ Using live payment keys or messaging real customers
- ❌ Reporting partial coverage as complete
