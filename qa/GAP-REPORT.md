# Rently — Phase 1 QA Audit & Gap Report

**Project:** Rently (UAE peer-to-peer and hub rental marketplace)
**Stack:** ASP.NET Core 10 MVC (Razor), ADO.NET over SQL Server, IIS self-contained win-x64, Bootstrap 5, vanilla JS. No SPA.
**Environment tested:** LIVE — https://rently.x1980.com (admin at `/admin`). Sandbox payment mode; no Stripe keys, no SMTP/SMS configured on the server.
**Date:** 4 December 2026.
**Method:** Playwright (Chromium/Chrome, Firefox, WebKit) drove the real site as guest, customer (`sara@rently.test`), member (`fatima@rently.test`) and staff (`admin@rently.test`, plus seeded limited roles). All raw data is under `qa/` (route/settings extracts, crawl, access matrix, responsive CSV + screenshots, scenario JSON, form and security probes).

> **Reported-bug and database note.** The eight Rently-specific reported items in section 3.12 of the brief were verified first (section 3 below). Direct SQL Server access and FTP to the server are **not available** in this session (the `rently_user` DB login and the FTP site folder that worked on 16 November now fail). Every result below therefore comes from the running application through the browser and HTTP, never from the database. Items that can only be confirmed in the DB or on the server are marked `NOT TESTED` with the reason. Current DB/FTP credentials are requested before Phase 2.

---

## 1. Summary

| Area | Found | Tested (HTTP 200 + checked) | Not tested |
|---|---|---|---|
| Page patterns (GET routes + static) | 142 | 128 | 14 (detail/download routes with no live id, `/setup`, `/admin/files/{id}`; listed in §2) |
| POST actions (forms/commands) | 154 | 97 unique exercised via scenarios + form audit | remainder are state-changers covered inside scenario chains |
| Responsive cells (page × size × browser × lang) | — | 6,602 rows in `qa/responsive-matrix.csv` | Firefox/WebKit run core sizes EN; Chromium runs all 16 sizes EN+AR |

**Scenario totals (deduplicated, authoritative result per check — see `qa/scenarios-*.md`):**

| Flow | Pass | Fail | Observations (INFO) | Not tested |
|---|---|---|---|---|
| Booking / payment / cancel / refund / extension / claim / review / favourites | 78 | 9 genuine (rest superseded — §6) | 26 | 3 |
| Member listing lifecycle | 12 | 0 | 0 | 1 |
| Account (register/login/password/profile/sessions) | 11 | 0 genuine | 1 | 0 |
| Support (contact, messages, cases) | 6 | 0 | 1 | 0 |
| Admin (roles/staff/inventory/locations/refunds/promos/exports/RBAC) | 10 | 1 (promo create form) | 1 | 1 |
| Security probes | 24 PASS | 0 exploitable | 3 info | 2 (DB-side) |
| Form audit (empty + invalid on 97 forms) | validation enforced | 1 real (built-in message leak on listing form) | — | record-edit forms skipped on LIVE |

**Bugs by severity (genuine, deduplicated):**

- **Critical:** 0. No crash, data loss, broken checkout, auth bypass, IDOR, XSS or secret leak was found.
- **High (reported bugs / money-adjacent):** 5 — no Thank-You page (#3); no image slider/zoom (#1); favourites UX (#4); rich-text editor missing on CMS pages, inventory terms and templates (#6/#7/#8); refund-policy page thin.
- **Medium:** multi-currency and country tax engine absent; branding limited to one colour (no logo/favicon/theme/fonts from admin); no WhatsApp/push/maps/social/analytics/reCAPTCHA integrations; no no-show/reschedule actions; mobile horizontal overflow on the messages thread; promo code silently ignored below its minimum spend.
- **Low:** tiny tap targets on dense tables at mobile widths; `X-Powered-By`/`Server` headers disclosed; demo passwords printed on the staff login page; one built-in validation message leaks on the listing form; no `/customer/claims` list page (404).

The application is **functionally solid**: every core money flow (reserve → pay → confirm → handover → return → deposit release, owner approval, extension approve+pay, cancellation refunds, damage claim → admin resolution → deposit split, manual refund) was executed end-to-end on the live site and behaved correctly, with matching arithmetic, notifications and audit entries. The gaps are the configurability, branding, rich-text and multi-currency requirements in the brief, plus the eight reported UX bugs — not defects in what already ships.

---

## 2. Coverage proof

Full per-page table: `qa/page-inventory.md` (**128 of 142 page patterns loaded with HTTP 200 and checked**). Every crawled URL is a concrete instance of one of those patterns; list pages were loaded with filters, detail pages with several real ids. The 14 not-tested patterns and why:

| Pattern | Reason |
|---|---|
| `/customer/bookings/{id}/receipt`, `/member/bookings/{id}/receipt`, `/admin/bookings/{id}/receipt` | Served as a **PDF download**, not an HTML page, so the crawler marks the GET "ERR"; tested directly — all return `application/pdf`, ~80 KB (scenarios C04a/b/c/f PASS). |
| `/member/earnings/statement`, `/admin/payouts/batch.csv` | File downloads — the statement PDF was fetched (C04e PASS); the payout batch CSV needs a pending batch. |
| `/customer/bookings/{id}/qr` | Returns a 397-byte PNG QR image (C04d) — valid, just not HTML. |
| `/admin/audit/{id}`, `/admin/roles/{id}`, `/admin/staff/{id}` | Detail routes reached via their list pages during scenarios; the bare pattern crawl saw a redirect/empty id. |
| `/checkout/{id}`, `/checkout/sandbox/{paymentRef}`, `/admin/files/{id}`, `/files/{id}` | Transient ids (a live checkout hold / a file id); exercised inside the booking scenarios, not as standalone pages. |
| `/setup` | First-run setup wizard — returns 404 because the site is already initialised (correct). |

Responsive coverage: `qa/responsive-matrix.csv` — representative pages across public/customer/member/admin at 320, 360, 375, 390, 414, 430, 768, 820, 844, 1024, 1280, 1366, 1440, 1536, 1920, 2560 px, Chromium EN + AR (RTL), plus Firefox and WebKit at the eight core sizes in EN. Screenshots in `qa/screenshots/<PageID>/`.

---

## 3. Project-specific reported bugs (section 3.12) — verified first

| # | Reported bug | Status | Evidence |
|---|---|---|---|
| 1 | Listing gallery must be a **slider with zoom/lightbox** (thumbnails, swipe, keyboard, full-screen) | **FAIL (confirmed)** | `/item/*` shows a main image plus up to 4 thumbnails; each thumbnail is an `<a target="_blank">` that opens the raw image in a new tab. No slider, no lightbox, no zoom, no swipe/keyboard handlers (scenario X01; code: `Views/Catalog/Item.cshtml`). |
| 2 | Homepage location dropdown must be **dynamic** (admin-managed, not hardcoded) | **PARTIAL** | The public emirate dropdown is driven by the setting `locations.emirates` (admin-editable at `/admin/settings/locations`). But admin filters/validation use the compiled constant `SettingsCatalog.Emirates` (`BookingsController.cs:59`, `ListingsController.cs:74`, `LocationsController.cs:118`, `MembersController.cs:62`). There is **no locations/cities table**; emirates are a comma-list setting, and admin and public read from different sources. |
| 3 | After booking, show a **Thank-You page** (reference, summary, next steps) | **FAIL (confirmed)** | After sandbox payment the user lands on the booking detail page `/customer/bookings/{id}` with a green flash "Sandbox payment recorded"; the page does show ref, status and price breakdown, but there is **no distinct thank-you/confirmation step** with "what happens next" (scenario B10, screenshot `qa/screenshots/scenarios/B10-after-pay.png`). |
| 4 | **Favourites**: "Add" refreshes and scrolls to top; "Remove" navigates to the item page | **FAIL (confirmed as current behaviour)** | Favouriting from a browse card reloads `/browse` to the top (scrollY 600 → 0, F06c). On the favourites page the whole card is a link overlaying the heart/Remove button, so a click opens the item detail instead of removing (F06x — top-most element at the button centre is `a.ic-title /item/1017`); the Remove **does** work when the form is submitted directly (F06y). Matches the reported behaviour; intended behaviour to be confirmed before fixing. |
| 5 | After submitting any form, the page should **scroll to top** | **PARTIAL** | Post-submit the page does load at the top (scrollY 0 on contact, register, profile). But forms that render **inline field errors** (e.g. `/contact`) put the first error below the fold, so a user at the top sees no message (F07a). Forms that render a top validation summary (register, member listing) show it in the viewport (F07b/c PASS). Behaviour is inconsistent across forms. |
| 6 | **Refund policy** page is confusing — rewrite clearly + make rich-text editable | **FAIL (confirmed)** | `/p/refund-policy` is a short generic CMS page; it is edited via a raw-HTML `<textarea>` (bug #7). No table of refund rules by timing. (The underlying engine is correct — see §6 cancellation results — only the public copy is thin.) |
| 7 | Admin → Website content → Pages: **Content must be a rich-text editor**, not raw HTML textarea | **FAIL (confirmed)** | `Areas/Admin/Views/Cms/Page.cshtml` uses plain `<textarea name="Body">` / `BodyAr`. No CKEditor/TinyMCE/Quill/Trix anywhere in the project (grep of views and wwwroot). |
| 8 | Admin → Inventory → item: **Pickup/Return/Rental/Damage terms must be rich-text** | **FAIL (confirmed)** | `Areas/Admin/Views/Inventory/Form.cshtml` — PickupInstructions, ReturnInstructions, RentalTerms, DamageTerms are plain textareas (also the member listing form and the notification-template editor `/admin/notifications/templates/*`, which exposes `{{placeholders}}` but no editor). |

---

## 4. Responsive & UI issues

Raw: `qa/responsive-matrix.csv` (6,602 cells) + screenshots. Pass/fail criteria: horizontal overflow > 2 px from a non-scroll element, clipped `nowrap` text, tap targets < 24 px on touch widths. The failures cluster into a small number of repeated causes, consistent across Chromium, Firefox and WebKit:

| Issue | Where | Sizes | Severity | Evidence |
|---|---|---|---|---|
| **Horizontal overflow on the messages thread** | `/member/messages` (and customer thread view) | 320–1024 px, worst 624 px overflow at 320 | Medium | The conversation pane `div.flex-grow-1.min-w-0` does not shrink; the page scrolls sideways. `qa/screenshots/M031/member-390x844-*.png`. RTL adds the `a.skip-link` 999 px offset. |
| **Tiny tap targets** (< 24 px) on dense tables and inline links | contact email, footer policy links, table headers and row refs on `/customer/bookings`, `/customer/payments`, `/customer/refunds`, `/customer/notifications`, `/customer/settings` toggles, member sidebar actions | all touch widths, LTR + RTL | Low (accessibility) | ~2,900 cells; e.g. `hello@rently.ae@105×19`, `BK-261051@66×19`, settings checkboxes `14×14`. |
| **Clipped "Messages" heading** | `/customer/messages`, `/member/messages` | all widths | Low | `nowrap` title truncates (`clipped text: Message`). |
| **`sitemap.xml` overflow** | `/sitemap.xml` raw XML view | 320–390 px | Ignore | Browser's raw-XML renderer, not app layout. |
| Homepage hero search card | `/` | 320–360 px | Low | 8–28 px overflow from the search card at the narrowest widths. |

No broken images, no console/page errors, and no failed requests were seen on real pages during the crawl at 1366 px. Page loads are fast (item and browse pages ~0.6 s; no page > 3 s on re-measure).

---

## 5. Functional bugs (buttons, forms, links, auth, roles)

- **Forms** (`qa/raw/forms.json`, 97 forms submitted empty and with invalid/boundary data): server-side validation is enforced everywhere with friendly messages; no 500s, no unhandled exceptions, no built-in ASP.NET message leaks **except one** — the member **listing create/edit** form still surfaces the raw `This field is required.` among its friendly messages (`/member/listings/new`, `/member/listings/{id}/edit`). Low severity; same family as the earlier `FriendlyModelErrorsFilter` work.
- **Record-edit forms were not blanked/garbage-saved on LIVE** (profile, bank, settings, listing/inventory edit) to avoid damaging real data; they are covered by positive scenario edits instead. A **settings boundary test** (VAT 150, service fee −5) was attempted with immediate restore.
- **Auth & roles** (`qa/raw/access-matrix.csv`, security §14): every protected URL redirects a logged-out visitor to the correct login with `returnUrl`. A **Support Agent** and a **Content Editor** opening `/admin/settings/payment-gateway`, `/admin/payouts` and `/admin/staff` by direct URL all get a styled **403 Access denied** (M05) — RBAC is enforced server-side, not just hidden in the menu. A **Finance Manager** correctly reaches `/admin/payments`, `/admin/refunds`, `/admin/commissions`, `/admin/reports`, `/admin/payouts`.
- **Links:** no empty/`#`/broken links on real pages (crawl `empty` array stayed clean after filtering Bootstrap toggles).
- **Favourites Remove click interception** (bug #4) is the one genuine functional click bug: the card link overlays the Remove button.

---

## 6. Business-flow results

Full matrices with evidence: `qa/scenarios-booking.md`, `qa/scenarios-listing.md`, `qa/scenarios-account.md`, `qa/scenarios-support.md`, `qa/scenarios-admin.md`. Highlights, all executed live:

**Booking (Rently-owned, instant):** reserve → sandbox pay → **Confirmed**; customer + staff notifications fired; admin shows the booking; staff handover + renter handover → **Active Rental** (both-sides confirmation enforced); renter return + staff return → **Returned**, deposit scheduled for release after the claim window; renter review accepted, shown in admin moderation and on the public item page; a second review on the same booking is refused. (BK-261044 far-future variant exposed the 12-hour pickup rule; the same-day BK-261055 ran the full chain — D01x–D06.)

**Booking (member-owned):** reserve → pay → **Pending Owner Approval** → owner approve → **Confirmed** → owner Ready → both-sides handover → **Active Rental**; overlapping dates for a second customer are blocked (RTL message verified); extension request → owner approve → customer pay (sandbox) → return date advances and an Extension payment row is recorded (BK-261047 20 Jan→21 Jan, F02); report-an-issue opens support case CS-45007 visible to staff; damaged return → **Returned** with claim prompt; owner opens a claim → booking **Disputed**, renter notified; admin reviews and resolves (Deduct from deposit AED 100) → both parties notified, deposit split (AED 100 to owner, AED 1,400 released), deduction shown in owner earnings; owner and renter reviews + owner response all post (E06–E12 all PASS).

**Dates & edges:** past start date and end-before-start are **rejected server-side** via forged POST ("The return time must be after the pickup time"), not only clamped by the picker (C01/C02); under-minimum-notice, over-maximum-duration, far-future and terms-not-accepted all blocked; overlapping booking blocked.

**Promo codes:** `WINTER15` applies −15% at checkout (−AED 202.13 on a AED 1,050 rental, B/C19); `HUB50` applies −AED 50 on a Rently item once the rental meets its AED 200 minimum (F04w) and is **rejected on a member-owned item** ("doesn't apply to this item", F05); an invalid code is rejected (B44). **Finding:** below the AED 200 minimum, `HUB50` is silently ignored at checkout with no message (F04x) — medium UX gap.

**Price arithmetic** verified on screen and on the PDF receipt: rental + service fee (15%) + VAT (5%) + deposit = total, consistent across checkout, booking page, receipt and admin.

**Cancellation / refund:** customer cancel ≥48 h before pickup → full refund incl. deposit (BK-261048 **Refunded**); customer cancel <48 h → **Partially refunded** (50% rental) + deposit back (BK-261049); owner cancel → full refund to renter (BK-261050); admin cancel → full refund + deposit queued + customer notified (BK-261051); all require a reason (validation enforced). Refund rows appear on the customer refunds page and in admin.

**Not covered / observations:** no-show and reschedule actions **do not exist** (C34 — only "Add note" and "Cancel with full refund" on an admin booking); a dedicated `/customer/claims` list page returns 404 (renter adds evidence from the booking/issues page instead, E10e).

---

## 7. Payment results

The UI offers **one** payment path: **full amount online, up front**, via Stripe Checkout. There is no deposit-only, pay-on-completion, cash, wallet or bank-transfer option. On the live server the gateway runs in **Sandbox** mode (a simulated "no real money taken" completion page).

| Case | Result | Evidence |
|---|---|---|
| Success (sandbox) | PASS | Reserve → pay → sandbox complete → Confirmed; one payment row (PAY-*), receipt, notifications. |
| Double-click Pay / double-submit sandbox complete | PASS | Exactly **one** payment row for BK-261054 (C22). |
| Refresh/re-submit reserve (idempotency) | PASS | Same checkout id returned, no second reservation (B19). |
| Abandon / expire hold | PASS | Unpaid holds expire (BK-261042/261043 show **Expired**). |
| Extension payment | PASS | Separate Extension payment row recorded (F02b). |
| Manual refund (admin) | PASS | Over-amount refused ("most that can still be refunded is AED 68.75"); partial AED 10 recorded, shown to customer (M09). |
| Declined / 3DS / expired / CVC test cards | **NOT TESTED** | No Stripe test keys on the server; sandbox mode bypasses the card form. Requires Stripe **test** keys to exercise `4000…0002` etc. |
| Webhook success/delay/missing | **NOT TESTED** | Needs Stripe test mode + webhook secret. |

---

## 8. Admin settings gap table (brief §3.6, A–M)

An admin **Settings** area **exists** at `/admin/settings/{page}` — **18 catalogued pages, 66 fields** (full list in `qa/settings-inventory.md`) stored in `dbo.SystemSettings` (secrets encrypted), plus custom pages for staff account, database backup and system info. Live change-and-verify confirmed: changing **Website name** appears on the public site immediately (C29); changing **brand primary colour** updates the public CSS variable (C30); both restored. Settings boundary values are validated (VAT/fee out-of-range rejected).

| § | Required | Status | Now / gap |
|---|---|---|---|
| **A General** | name, tagline, contact, **WhatsApp**, address, **map**, **social**, languages, timezone, date format, maintenance | **PARTIAL** | Has name, tagline, support email, legal address, currency, timezone, date format, maintenance mode. **Missing:** WhatsApp, map location, social links, multi-language toggle (EN/AR exist in code but not an admin list). |
| **B Branding/theme — website** | logo light/dark, favicon, OG image; full colour palette; button styles; fonts; header/footer/hero/sections/menus; template switch; live preview; reset | **MISSING (mostly)** | Only `brand.primaryColor` (one colour, injected as `--rn-brand-custom`) + company legal details. **No logo/favicon/OG upload, no secondary/accent/background/text/link/status colours, no button styles, no fonts, no section/menu management, no template switch, no preview/reset.** |
| **C Branding — admin panel** | admin logo, colours, fonts, sidebar, login branding | **MISSING** | Admin theme is fixed in `wwwroot/css/admin.css`. |
| **D Currency & tax** | see §11 | **MISSING** | Single currency AED; VAT 5% flat. |
| **E Payment gateways** | Stripe keys + webhook secret, test/live toggle, enable methods, deposit %, encrypted/masked | **PARTIAL** | Stripe secret key field exists (encrypted). **Missing:** publishable key + webhook secret fields in UI, explicit test/live toggle, per-method enable, deposit %. |
| **F Email (SMTP)** | host/port/encryption/user/pass/from/reply-to, **test send**, delivery log | **EXISTS & WORKS** | 7 SMTP fields; a **Send test** button returns "SMTP host is not configured" when empty (C33a); a **delivery log** at `/admin/notifications/logs` records every attempt (Queued/Sent/Failed). Not configured on this server. |
| **G SMS / WhatsApp / Push** | SMS creds + sender, WhatsApp API, FCM push, test + log | **PARTIAL** | An SMS settings page exists (a Send-test validates the number, C33b). **No** WhatsApp, **no** FCM/push, **no** provider credential fields populated. |
| **H Notification matrix** | every event × channel toggle, per recipient type | **PARTIAL** | Customer preference matrix exists (`/customer/settings`: 27 toggles = Email/SMS/In-app × 9 events). Admin has 134 **templates** across 52 event keys. **Missing:** a single admin event × channel on/off matrix with customer/member/admin recipient columns. |
| **I Templates** | email/SMS/invoice/receipt, rich editor, placeholders, preview, test, reset | **PARTIAL** | 134 notification templates (Email 31, SMS 10, In-app 93; EN 72, AR 62) editable with `{{placeholders}}`; receipt/statement render as PDF. **Editor is a plain textarea** (no rich text, no preview, no per-template test send, no reset). Invoice/credit-note templates not separately present. |
| **J Content & legal** | all CMS pages rich-text; SEO per page; dynamic lists | **PARTIAL** | CMS pages, FAQ, banners, promotions, footer all admin-managed; SEO title/description/OG per page + global defaults exist. **But every HTML body is a raw textarea** (bugs #6/#7). Emirates list is a setting; categories are a table; condition/topic option lists are hardcoded. |
| **K Business rules** | booking lead times, buffers, cancellation windows, late fees, commission, min order, deposits | **EXISTS & WORKS** | Service fee, VAT, instant-booking, owner-response hours, max days, min notice, deposit min/max + claim window + auto-release, cancellation free-hours + partial %, late-fee grace/hourly/daily-max, payout min/max/hold, commission % — all admin-editable and applied (verified in flows). |
| **L Users & security** | staff users, roles & permissions, audit log | **EXISTS & WORKS** | Staff CRUD + invitation; custom roles with 26 permission modules; **audit log** records role/staff/booking changes and exports to CSV (M04/M12b); RBAC enforced (M05). |
| **M Mobile app distribution** | APK/PWA | **N/A** | No APK and no PWA (see §12). |

---

## 9. Templates

- **Notification templates:** 134 rows across **52 distinct event keys**, by channel **Email 31 / SMS 10 / In-app 93**, by language **EN 72 / AR 62**, editable at `/admin/notifications/templates/{id}` and creatable at `/admin/notifications/templates/new` (fields: name, eventKey, channel, audience Customer/Member/Admin, language, status, subject, body).
- **Documents:** booking **receipt** (PDF, per customer/member/admin), member **earnings statement** (PDF) — generated, not template-editable from admin.
- **Editable?** Yes for text, but via a **plain `<textarea>`** — no rich-text editor, no sample-data **preview**, no per-template **test send**, no **reset to default**.
- **Missing:** a dedicated **invoice** template and **credit-note/refund-note** template; WhatsApp and push channels; a single preview/test workflow.

---

## 10. Integrations

| Integration | In code? | In admin settings? | Works end-to-end? | Verdict |
|---|---|---|---|---|
| **Stripe** (payments) | Yes (Stripe Checkout; sandbox + test + live modes) | Partly (secret key field only) | Sandbox success verified; test/live not exercised (no keys) | **CONFIGURED BUT NOT WIRED FOR TEST** — add publishable + webhook secret fields, test-mode toggle. |
| **SMTP (email)** | Yes | Yes (7 fields, send-test, delivery log) | Not on this server (host not configured) | **CONFIGURED, NOT ENABLED** — needs server SMTP credentials. |
| **SMS** | Yes (page + send-test) | Partial (no provider creds populated) | No | **CODE ONLY / NOT CONFIGURED.** |
| **WhatsApp** | No | No | No | **MISSING.** |
| **Push / FCM** | No | No | No | **MISSING.** |
| **Google Maps / location** | No (address is free text; lat/long on hub form only) | No | No | **MISSING.** |
| **Social login** | No | No | No | **MISSING.** |
| **reCAPTCHA / bot protection** | No (relies on rate limiting) | No | n/a | **MISSING.** |
| **Analytics** | No | No | n/a | **MISSING.** |
| **File storage** | Local server (`/files/{id}`, resized `?w=`) | n/a | Yes (uploads, magic-byte validation) | **WORKING (local).** |

Because SMTP/SMS are not configured on the server, every outbound email/SMS is **Queued** in the delivery log rather than sent. In-app notifications fire correctly for every event triggered during the audit.

---

## 11. Multi-currency & tax

**Current state:** single currency **AED** (the `currency.code` setting offers only AED; `AED` literal appears in 24 code locations — `qa/hardcoded-values.md` #4). Tax is a single flat **VAT 5%** (`pricing.vatRate`), applied exclusive of the rental and shown on receipts.

**Gap vs the brief:** no base/additional-currency management, no per-currency symbol/position/decimals/rounding, no exchange-rate entry or API, no country→currency/tax/timezone mapping, no configurable tax engine (UAE 5% / KSA 15% / India GST split / Qatar 0% / US state rates / zero-rated), no customer currency switch, no gateway currency-support check, no per-currency reporting. This is a **Phase-2 build**, not a fix.

---

## 12. APK / PWA

**N/A.** Rently is a server-rendered responsive website. There is no Android APK, no `manifest.webmanifest`, no service worker, no "Download App"/QR flow, and no PWA mobile-frame mode. If the client wants section 3.10, it is new work; otherwise mark the requirement not applicable.

---

## 13. Hardcoded values that should move to settings

Full table with file:line and occurrence counts: `qa/hardcoded-values.md`. Priority items:

1. **Theme palette, button styles, fonts, radius** — fixed in `wwwroot/css/*.css` (85 colour occurrences); only `brand.primaryColor` is configurable.
2. **Logo / favicon / OG image** — shipped as files in `wwwroot/images/logo/*`; no upload.
3. **Currency `AED`** — 24 locations; needs the currency module.
4. **Emirates list** — admin filters use the compiled `SettingsCatalog.Emirates` constant while the public site uses the `locations.emirates` setting (bug #2); should be one admin-managed locations table.
5. **Timezone / date-format** options (single/limited), **condition / cancellation / return-condition / issue-type / contact-topic** option lists, **social links / WhatsApp / map** (absent from the footer), **rate limits** and **session lifetime** constants.

---

## 14. Security & quality findings

Raw: `qa/raw/security.json` + curl probes. **No exploitable issue found.**

- **XSS:** a chat message and a CMS page body with `<img onerror>`, `<script>`, `javascript:` and `onclick` payloads are **stripped/encoded server-side** — the saved CMS page renders the marker text but none of the raw tags (S07, scenario C25). Allow-list sanitiser confirmed.
- **File upload:** `.jpg`/`.exe`/`.svg` disguised non-images are **rejected** ("Upload a JPG, PNG, WEBP or PDF file") by magic-byte check; nothing stored (C26).
- **IDOR:** another customer opening someone else's booking, QR, or message thread gets **404**; a non-owning member gets 404 (S01/S03/S04/S05). The booking **receipt** by another customer **302-redirects to the booking page, which then 404s** — safe, but a direct 403/404 on the receipt would be cleaner (S02).
- **CSRF:** POST without the antiforgery token is **rejected (400)** (S06).
- **Secrets:** none in page source, `site.js`, or the login page beyond the intentional demo-account box; `appsettings*.json`, `web.config`, `Rently.dll`, `App_Data/*` all return 404 (S10–S18).
- **Headers:** `Content-Security-Policy` (script-src 'self', form-action self + Stripe), `Strict-Transport-Security` (1 year, includeSubDomains), `X-Content-Type-Options: nosniff`, `Cross-Origin-Opener-Policy`, `Referrer-Policy`, `Permissions-Policy` all present. HTTP→HTTPS 307. Cookies `Secure; HttpOnly; SameSite=None; Partitioned`.
- **Rate limiting:** login locks to **429 after 6 failed attempts** (S27).
- **Error pages:** `/item/999999` → styled 404 (no stack trace); malformed `?min=abc&page=-1&sort='--` → 200, no crash (S29/S30).
- **Minor disclosures (low):** `X-Powered-By: ASP.NET` and `Server: Microsoft-IIS/10.0` headers; the staff login page prints **demo account passwords** (`admin@rently.test / Demo@2026`, etc.) — fine for a demo, **must be removed for client handover**.
- **Accessibility:** tap-target and clipped-text issues in §4; alt text and labels present on forms; focus and contrast not formally audited.

---

## 15. Prioritised fix plan (Phase 2 — after approval)

Severity: Critical / High / Medium / Low. No Critical items.

| ID | Title | Sev | Area | Files (indicative) | Approach | Effort |
|---|---|---|---|---|---|---|
| F-01 | Reusable **rich-text editor** + server sanitise, used on CMS pages, inventory terms, member listing terms, notification templates (bugs #6/#7/#8) | High | Admin + shared | `Areas/Admin/Views/Cms/Page.cshtml`, `Inventory/Form.cshtml`, `Member/Views/Listings/*`, `Notifications/Edit.cshtml`, new `_RichText` partial, existing `HtmlSanitizer` | One Quill/TinyMCE partial; keep allow-list sanitiser on save; render sanitised HTML | M |
| F-02 | **Thank-You / confirmation page** after payment (ref, summary, next steps) (#3) | High | Checkout | `CheckoutController`, new `Views/Checkout/ThankYou.cshtml` | Redirect post-payment to a dedicated confirmation view before the booking page | S |
| F-03 | **Image gallery** slider with thumbnails, swipe, keyboard, lightbox/zoom (#1) | High | Public item | `Views/Catalog/Item.cshtml`, a light JS gallery | Replace new-tab thumbnails with a slider + lightbox | M |
| F-04 | **Favourites** UX: no scroll-to-top on add; fix Remove click interception; confirm intended Remove→item behaviour (#4) | High | Public + customer | browse/item/favourites views, `InboxController` | AJAX toggle (no reload); stop the card link covering the Remove control | S |
| F-05 | **Rewrite Refund Policy** copy with a clear rules table; edit via the new editor (#6) | High | CMS | CMS page content | Content + F-01 | S |
| F-06 | **Branding & theme** from admin: logo/favicon/OG upload, full colour palette, button styles, fonts, "reset to default", live preview; generate CSS variables (brief B/C, hardcoded #1–3) | High | Settings + theming | `SettingsCatalog`, new typed branding store, `wwwroot/css` → variables, admin theme | New settings group + CSS-variable layer; migration with current look as defaults | L |
| F-07 | **Multi-currency + country tax engine** (brief D/§11) | Medium | New module | currencies/taxes tables, money handling, receipts, gateway | Typed tables, store currency+rate per amount, country→currency/tax map, customer switch | L |
| F-08 | **Notification matrix** (event × channel × recipient) + **template preview/test send/reset**; add **invoice** + **credit-note** templates (brief H/I) | Medium | Admin notifications | `NotificationsController`, templates store | Matrix UI over existing templates; preview with sample data | M |
| F-09 | **Integrations in admin:** Stripe publishable + webhook secret + test/live toggle + per-method enable; SMS provider creds; WhatsApp; FCM push; Google Maps; reCAPTCHA; analytics (brief E/G/3.7) | Medium | Settings | `SettingsCatalog`, service wiring | Add fields (encrypted/masked) + test buttons per integration | L |
| F-10 | **Locations table** (admin-managed cities/emirates) used by public and admin alike (#2, hardcoded #6) | Medium | Data + admin | locations store, admin filters | Replace the emirates constant/setting with one table | M |
| F-11 | **No-show / reschedule** booking actions (and a customer **claims list** page) | Medium | Booking | `BookingsController`, booking views, status machine | New transitions + UI; `/customer/claims` list | M |
| F-12 | **Promo below minimum** shows a message instead of silently ignoring | Medium | Checkout | `CheckoutController` quote logic | Surface "code needs AED X minimum" at checkout | S |
| F-13 | **Responsive:** fix `/member`/`/customer` messages-thread horizontal overflow; enlarge tap targets on dense tables; stop "Messages" title clipping | Medium | CSS/views | `main.css`, messages views | `min-w-0`/flex fixes, min 44 px targets, wrap title | M |
| F-14 | **Hardening:** remove demo-password box on staff login for production; suppress `X-Powered-By`/`Server`; direct 403/404 on cross-user receipt; remove leftover `This field is required.` on the listing form | Low | Security/polish | login view, `Program.cs`/IIS, `BookingsController`, `FriendlyModelErrorsFilter` | Small edits | S |

---

### Test data created on LIVE (for cleanup)

All prefixed `QA_TEST_` / `QA-TEST-` / `qa_test_`. Bookings: **BK-261042 … BK-261059** (reservations, paid sandbox bookings, cancellations, disputes DS-1041, cases **CS-45007**, contact ref **C-1005**). Listings: member **RN-2043** ("QA_TEST_ Projector", approved then archived); admin inventory **2044**. Users: `qa_test_1796373717@rently.test`. Staff: `qa_test_staff_*@rently.test` (role **QA_TEST_ Support Only**, disabled). Location **QATEST** (inactive). Refund on BK-261054 (AED 10). CMS page `qa-test-xss` (set to Draft/404). Messages thread 8702 and 7701 (XSS-payload message), reviews on BK-261044/261055/261056. Rate-limit attempts for `qa.ratelimit@rently.test`. A short cleanup script can delete these by prefix once Phase 2 starts.

### Blocked / needs from client before Phase 2

1. **Current SQL Server and FTP credentials** (the 16-Nov ones fail) — needed to confirm DB-side state, run migrations and deploy.
2. **Stripe test keys + webhook secret** — to test declined/3DS/expired cards and webhooks.
3. **Server SMTP + SMS provider credentials** — to verify real email/SMS delivery.
4. Decision on **no-show/reschedule** rules and the **intended favourites** behaviour (#4).
5. Confirmation of **multi-currency/tax** and **APK/PWA** scope (large items).

---

**Phase 1 is complete. No code has been changed. Awaiting your "approved" (or approval of specific items) before starting Phase 2.**
