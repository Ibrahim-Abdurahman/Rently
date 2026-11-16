# Rently — feature coverage report

Statuses: **Implemented** (built and database-backed; compiled and page renders verified, not yet run against SQL
Server) · **Implemented and Tested** (as Implemented, plus core logic covered by executed unit tests) · **Partially
Implemented** · **Not Implemented** · **Requires External Credentials** · **Requires Deployment Configuration**.

Important: no workflow has been executed against SQL Server yet (see `QA-REPORT.md`). "Implemented" therefore means
"complete in code, compiles, renders"; the first database run on your machine is the final confirmation.

## Public website
| Feature | Status | Notes |
|---|---|---|
| Home page (CMS sections, banners, featured categories/items, Rently-owned items, FAQ) | Implemented | Sections/banners editable in Admin → Website content |
| Browse & search (keyword, category, subcategory, emirate, owner type, price, rating, date availability, sort, paging) | Implemented | Sort keys allow-listed |
| Categories and category pages | Implemented | |
| Item page (gallery, specs, price table, deposit, rules, availability calendar, reviews, booking form, live quote) | Implemented and Tested | Quote logic unit-tested |
| Member public profile | Implemented | |
| Favourites, report listing | Implemented | |
| CMS pages (about, how it works, policies), help/FAQ, contact form | Implemented | Contact rate-limited |
| Become-a-member landing | Implemented | |
| sitemap.xml / robots.txt | Implemented | Settings-controlled |
| Arabic (right-to-left) on the public site, with a language switcher | Implemented | English/Arabic switch on every public and portal page; choice saved in a cookie and on the user's profile |
| Distance-from-me filter, banner click tracking | Not Implemented | Minor |

## Authentication
| Feature | Status | Notes |
|---|---|---|
| Registration with validation, 18+ and terms | Implemented and Tested | Password policy tested |
| Login, lockout, rate limiting, generic errors | Implemented | |
| Server-side sessions, idle/absolute timeout, revocation | Implemented | Verified logout redirect with fake data layer |
| Secure logout + Back-button protection | Implemented and Tested | no-store headers verified at runtime |
| Email verification, resend | Implemented | Delivery Requires External Credentials (SMTP) |
| Mobile OTP verification | Requires External Credentials | Needs SMS gateway |
| Forgot/reset password (users and staff) | Implemented | Email delivery needs SMTP |
| Staff login, forced password change, expiry, IP allow-list | Implemented | |
| First-run admin setup with one-time code | Implemented | No default password |
| Two-factor authentication | Not Implemented | Phase 2 |

## Customer portal
| Feature | Status | Notes |
|---|---|---|
| Full Arabic interface (RTL) | Implemented | Emails/SMS/in-app notifications in the customer's chosen language |
| Dashboard | Implemented | |
| Bookings list and detail with timeline, ledger, deposit status | Implemented | |
| Cancel with policy refund preview | Implemented and Tested | Refund rules unit-tested |
| Confirm pickup / return, handover QR | Implemented | QR rendering not tested here |
| Extensions (request, pay) | Implemented | |
| Report an issue (with files), open claim, add evidence | Implemented | |
| Reviews | Implemented | |
| Messages (with contact masking before confirmation) | Implemented and Tested | Masking tested |
| Payments, receipts (PDF), refunds and deposits | Implemented | PDF rendering not tested here |
| Notifications and preferences | Implemented | |
| Profile, ID document upload, security (password, sessions, login history, closure) | Implemented | |
| Member application (IBAN validated + encrypted, ID hashed) | Implemented and Tested | IBAN checksum tested |

## Member portal
| Feature | Status | Notes |
|---|---|---|
| Full Arabic interface (RTL) | Implemented | Category names shown in Arabic; members' own listing text shown as written |
| Dashboard with balances and queues | Implemented | |
| Listings CRUD (photos, specs, extra charges, pricing/discount/deposit limits from settings, approval rules) | Implemented | |
| Availability blocks and calendar | Implemented | Overlap-checked |
| Pickup locations | Implemented | |
| Booking requests (approve/decline), ready, handover, return with condition | Implemented | |
| Owner cancellation, claims, evidence, renter reviews | Implemented | |
| Extensions decide | Implemented | |
| Earnings, monthly PDF statement | Implemented | PDF not tested here |
| Payout request, bank account change with hold | Implemented | Whole available balance per request |
| Reviews and responses, messages, notifications, profile | Implemented | |

## Admin panel
| Feature | Status | Notes |
|---|---|---|
| English-only interface | Implemented | As requested; admins enter Arabic versions of categories, website pages, homepage sections, banners, FAQ, footer links and notification templates |
| Dashboard (KPIs, charts, queues) | Implemented | |
| Global search | Implemented | |
| Users (status, notes, sessions, reset), ID verification queue | Implemented | |
| Member applications and members | Implemented | |
| Categories, subcategories, category fields | Implemented | |
| Listings and approvals, listing reports, featured | Implemented | |
| Bookings (detail, actions on behalf, notes) | Implemented | |
| Pickups / returns / late returns queues | Implemented | |
| Support cases and contact messages | Implemented | Reply to contact is a mailto link |
| Messages moderation, reviews moderation | Implemented | |

## Inventory (Rently-owned)
| Feature | Status | Notes |
|---|---|---|
| Rently items CRUD, photos, locations, asset data | Implemented | |
| Maintenance records with calendar blocks, condition history, location assignment | Implemented | |
| Rently locations and opening hours | Implemented | |
| Auto-cancel bookings when item marked damaged | Not Implemented | Staff cancel per booking |

## Booking engine
| Feature | Status | Notes |
|---|---|---|
| Pricing (daily/weekly/monthly, discounts, promo codes, extra charges, service fee, VAT) | Implemented and Tested | |
| Availability and overlap with buffer | Implemented and Tested | Overlap logic tested; SQL query not executed |
| Double-booking prevention (app lock + transaction + checkout hold + idempotency) | Implemented | Integration test written, not executed |
| State machine with history | Implemented and Tested | |
| Owner approval / instant booking, response deadline auto-expiry | Implemented | |
| Hourly rentals | Not Implemented | Phase 2 |

## Payments
| Feature | Status | Notes |
|---|---|---|
| Sandbox mode (clearly labelled) | Implemented | |
| Stripe Checkout | Requires External Credentials | Code complete; needs Stripe keys |
| Webhook verification and de-duplication | Implemented and Tested | Signature logic tested |
| Server-side payment confirmation (never via redirect) | Implemented | |
| Refunds via Stripe with idempotency | Requires External Credentials | Sandbox refunds implemented |
| Other gateways (Network International, Telr, etc.) | Not Implemented | Stripe chosen |

## Commission
| Feature | Status | Notes |
|---|---|---|
| 5% default, configurable with effective date, history | Implemented and Tested | Default in seed tested |
| Rate snapshotted per booking; new rate affects new bookings only | Implemented and Tested | |
| Append-only commission ledger, reversals on cancellation | Implemented | |
| Rently-owned revenue allocation (no commission) | Implemented and Tested | |

## Member earnings, payouts, refunds, deposits
| Feature | Status | Notes |
|---|---|---|
| Earnings lifecycle (Pending → Available → Requested → Paid; On hold during disputes) | Implemented | |
| Earning adjustments with reason | Implemented | |
| Payout approval, processing, completion with bank reference, reject/fail | Implemented | Bank transfer done outside Rently |
| Payout bank batch CSV (audited IBAN decryption) | Implemented | |
| Customer cancellation refunds by policy, owner/admin full refunds | Implemented and Tested | |
| Manual refunds with second approval above threshold | Implemented | |
| Deposits held as liabilities, auto-release after claim window, deductions via claims | Implemented | |
| Card pre-authorisation for deposits | Partially Implemented | Deposit is captured then refunded |

## Pickup, return, extensions, late returns, disputes
| Feature | Status | Notes |
|---|---|---|
| Two-sided pickup confirmation with ID check and condition | Implemented | |
| Return confirmation with condition, inventory condition history | Implemented | |
| Extensions with availability check and payment | Implemented | |
| Return-due / overdue detection, reminders, late fee (grace, hourly, daily cap), escalation case | Implemented and Tested | Late fee tested |
| Disputes: open, evidence, review, resolve with deduction/refund | Implemented | |

## Reviews, notifications, CMS, reports
| Feature | Status | Notes |
|---|---|---|
| Two-way reviews, responses, moderation, rating recalculation | Implemented | |
| In-app notifications | Implemented | |
| Email (SMTP) with templates, outbox, retries, logs | Requires External Credentials | |
| SMS (HTTP gateway), quiet hours, daily limit | Requires External Credentials | |
| Template editor with preview | Implemented and Tested | Rendering tested |
| CMS pages with versions, sanitising, scheduling; banners, sections, featured, promotions, FAQ, footer | Implemented and Tested | Sanitiser tested |
| 37 reports with date range, chart, CSV/Excel/PDF | Implemented | Excel/CSV writer tested; all 37 opened and exported in UAT (see UAT-REPORT.md) |
| Scheduled report emails | Not Implemented | |

## Admin settings, staff, audit, security
| Feature | Status | Notes |
|---|---|---|
| 18 data-driven settings pages + commission, account, backup, system | Implemented and Tested | Every setting has a consumer (tested) |
| Secrets encrypted, masked | Implemented | |
| Staff, roles and permission matrix, financial/sensitive restrictions | Implemented and Tested | Permission seed coverage tested |
| Audit log (append-only), settings history, security events, login attempts | Implemented | |
| Database backup from admin | Requires Deployment Configuration | Needs `Rently:BackupPath` + `db_backupoperator` |
| Maintenance mode | Implemented | |
| HTTPS, HSTS, keys/uploads folders | Requires Deployment Configuration | See DEPLOYMENT-IIS.md |
| Security controls (CSRF, XSS, SQLi, IDOR, uploads, headers) | Implemented and Tested | See SECURITY-REPORT.md |
| Antivirus scanning, image re-encoding | Not Implemented | Recommended |
