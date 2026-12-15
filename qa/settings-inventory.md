# Settings inventory (what exists today)

Source: `Rently/Infrastructure/SettingsCatalog.cs` (single catalog; values stored in `dbo.SystemSettings`, secrets encrypted, edited at `/admin/settings/{page}`).
Pages: 18. Fields: 66. Also present: `/admin/settings/account` (staff profile/password/sessions) and `/admin/settings/backup` (database backup) as custom pages, and `/admin/settings/system` (system information).

| Page (group) | URL | Section | Field key | Label | Type | Options / notes |
|---|---|---|---|---|---|---|
| General (Marketplace) | /admin/settings/general | Website | `site.name` | Website name | Text * |  |
| General (Marketplace) | /admin/settings/general | Website | `site.tagline` | Tagline | Text |  |
| General (Marketplace) | /admin/settings/general | Region and format | `currency.code` | Currency | Select | AED |
| General (Marketplace) | /admin/settings/general | Region and format | `region.timezone` | Time zone | Select | Asia/Dubai |
| General (Marketplace) | /admin/settings/general | Region and format | `region.dateFormat` | Date format | Select | dd MMM yyyy, dd/MM/yyyy, yyyy-MM-dd |
| General (Marketplace) | /admin/settings/general | Maintenance mode | `maintenance.enabled` | Maintenance mode | Bool |  |
| Branding (Marketplace) | /admin/settings/branding | Company | `brand.legalName` | Legal name | Text * |  |
| Branding (Marketplace) | /admin/settings/branding | Company | `brand.tradeLicence` | Trade licence number | Text |  |
| Branding (Marketplace) | /admin/settings/branding | Company | `brand.trn` | Tax registration number (TRN) | Text |  |
| Branding (Marketplace) | /admin/settings/branding | Company | `brand.address` | Registered address | Text |  |
| Branding (Marketplace) | /admin/settings/branding | Company | `brand.supportEmail` | Support email | Email * |  |
| Branding (Marketplace) | /admin/settings/branding | Look | `brand.primaryColor` | Primary brand colour | Color |  |
| Registration (Accounts) | /admin/settings/registration | Registration | `reg.enabled` | Enable registration | Bool |  |
| Registration (Accounts) | /admin/settings/registration | Registration | `reg.requireEmailVerification` | Email verification required before booking | Bool |  |
| Registration (Accounts) | /admin/settings/registration | Registration | `reg.requireMobileVerification` | Mobile verification required before booking | Bool |  |
| Registration (Accounts) | /admin/settings/registration | Password rules | `pw.minLength` | Minimum length | Int |  |
| Registration (Accounts) | /admin/settings/registration | Password rules | `pw.upperLower` | Require upper and lower case | Bool |  |
| Registration (Accounts) | /admin/settings/registration | Password rules | `pw.number` | Require a number | Bool |  |
| Registration (Accounts) | /admin/settings/registration | Password rules | `pw.symbol` | Require a symbol | Bool |  |
| Members (Accounts) | /admin/settings/members | Member applications | `member.applicationsEnabled` | Accept member applications | Bool |  |
| Members (Accounts) | /admin/settings/members | Member applications | `member.requireVerifiedId` | Require a verified ID document before approval | Bool |  |
| Members (Accounts) | /admin/settings/members | Member applications | `member.approvalSlaHours` | Approval target | Int |  |
| Security (Accounts) | /admin/settings/security | Sessions | `session.customerIdleMinutes` | Customer and member idle timeout | Int |  |
| Security (Accounts) | /admin/settings/security | Sessions | `session.adminIdleMinutes` | Admin idle timeout | Int |  |
| Security (Accounts) | /admin/settings/security | Sessions | `session.customerAbsoluteHours` | Customer maximum session length | Int |  |
| Security (Accounts) | /admin/settings/security | Log-in protection | `login.maxAttempts` | Failed attempts before lockout | Int |  |
| Security (Accounts) | /admin/settings/security | Log-in protection | `login.lockoutMinutes` | Lockout duration | Int |  |
| Security (Accounts) | /admin/settings/security | Log-in protection | `staff.passwordExpiryDays` | Staff password expiry | Int |  |
| Listings (Rentals) | /admin/settings/listings | Approval | `listing.requireApproval` | Require approval before publishing | Bool |  |
| Listings (Rentals) | /admin/settings/listings | Photos | `listing.minImages` | Minimum photos | Int |  |
| Bookings (Rentals) | /admin/settings/bookings | Confirmation | `booking.allowInstant` | Allow instant booking | Bool |  |
| Bookings (Rentals) | /admin/settings/bookings | Confirmation | `booking.ownerResponseHours` | Owner response window | Int |  |
| Bookings (Rentals) | /admin/settings/bookings | Limits | `booking.maxDays` | Maximum rental duration | Int |  |
| Bookings (Rentals) | /admin/settings/bookings | Limits | `booking.minNoticeHours` | Minimum notice (marketplace floor) | Int |  |
| Rental pricing (Rentals) | /admin/settings/pricing | Fees | `pricing.serviceFee` | Customer service fee | Decimal |  |
| Rental pricing (Rentals) | /admin/settings/pricing | Fees | `pricing.vatRate` | VAT rate | Decimal |  |
| Rental pricing (Rentals) | /admin/settings/pricing | Fees | `pricing.allowDiscounts` | Allow long-rental discounts on listings | Bool |  |
| Security deposits (Rentals) | /admin/settings/deposits | Deposits | `deposit.min` | Minimum deposit | Decimal |  |
| Security deposits (Rentals) | /admin/settings/deposits | Deposits | `deposit.max` | Maximum deposit | Decimal |  |
| Security deposits (Rentals) | /admin/settings/deposits | Deposits | `deposit.claimWindowHours` | Owner claim window after return | Int |  |
| Security deposits (Rentals) | /admin/settings/deposits | Deposits | `deposit.autoRelease` | Release deposits automatically after the claim window | Bool |  |
| Cancellation and refunds (Rentals) | /admin/settings/cancellation | Customer cancellation | `cancel.freeHours` | Full refund if cancelled at least | Int |  |
| Cancellation and refunds (Rentals) | /admin/settings/cancellation | Customer cancellation | `cancel.partialPercent` | Refund of rental when cancelled later (before pickup) | Decimal |  |
| Cancellation and refunds (Rentals) | /admin/settings/cancellation | Refund processing | `refund.processingText` | Refund time shown to customers | Text |  |
| Late returns (Rentals) | /admin/settings/late-returns | Late fees | `late.enabled` | Charge late fees | Bool |  |
| Late returns (Rentals) | /admin/settings/late-returns | Late fees | `late.graceMinutes` | Default grace period | Int |  |
| Late returns (Rentals) | /admin/settings/late-returns | Late fees | `late.hourlyFee` | Default hourly late fee | Decimal |  |
| Late returns (Rentals) | /admin/settings/late-returns | Late fees | `late.dailyMax` | Default daily cap | Decimal |  |
| Locations and privacy (Rentals) | /admin/settings/locations | Service area | `locations.emirates` | Emirates served | Multi |  |
| Payment gateway (Money) | /admin/settings/payment-gateway | Stripe credentials | `stripe.secretKey` | Secret key | Secret |  |
| Member payouts (Money) | /admin/settings/payouts | Payouts | `payout.min` | Minimum payout | Decimal |  |
| Member payouts (Money) | /admin/settings/payouts | Payouts | `payout.max` | Maximum per request | Decimal |  |
| Member payouts (Money) | /admin/settings/payouts | Payouts | `payout.holdDaysAfterIbanChange` | Hold payouts after IBAN change | Int |  |
| Email (Communication) | /admin/settings/email | SMTP | `smtp.enabled` | Send email | Bool |  |
| Email (Communication) | /admin/settings/email | SMTP | `smtp.host` | SMTP host | Text |  |
| Email (Communication) | /admin/settings/email | SMTP | `smtp.port` | SMTP port | Int |  |
| Email (Communication) | /admin/settings/email | SMTP | `smtp.ssl` | Use TLS | Bool |  |
| Email (Communication) | /admin/settings/email | SMTP | `smtp.username` | SMTP username | Text |  |
| Email (Communication) | /admin/settings/email | SMTP | `smtp.password` | SMTP password | Secret |  |
| Email (Communication) | /admin/settings/email | SMTP | `smtp.fromName` | Sender name | Text |  |
| Notifications (Communication) | /admin/settings/notifications | Reminders | `notify.pickupReminderHours` | Pickup reminder | Int |  |
| Notifications (Communication) | /admin/settings/notifications | Reminders | `notify.returnReminderHours` | Return reminder | Int |  |
| Notifications (Communication) | /admin/settings/notifications | Reminders | `notify.smsQuietStart` | SMS quiet hours start | Int |  |
| Notifications (Communication) | /admin/settings/notifications | Reminders | `notify.smsQuietEnd` | SMS quiet hours end | Int |  |
| SEO (Marketplace) | /admin/settings/seo | Meta | `seo.homeTitle` | Homepage title | Text |  |
| SEO (Marketplace) | /admin/settings/seo | Meta | `seo.sitemap` | Publish sitemap.xml | Bool |  |

## Integrations present in code

| Integration | In code | Configurable in admin | Notes |
|---|---|---|---|
| Stripe Checkout | yes (`Services/PaymentService.cs`, webhook `/payments/webhook/stripe`) | yes: `/admin/settings/payment-gateway` (mode Sandbox/Test/Live, secret key, webhook secret, "Test connection") | Only gateway. Publishable key not needed (hosted Checkout). |
| SMTP email | yes (`SmtpEmailSender`) | yes: `/admin/settings/email` (host, port, SSL, user, password, from, "Send test") | Not configured on live: all email delivery rows are Skipped. |
| SMS | yes (`HttpSmsSender`, generic JSON POST + bearer key) | yes: `/admin/settings/sms` (endpoint, key, sender ID, daily limit, "Send test") | No named provider (Twilio etc.). Not configured on live. |
| WhatsApp | no | no | missing |
| Push / FCM | no | no | missing (no PWA/app) |
| Google Maps / location | no | n/a | pickup areas are text + emirate list |
| Social login | no | no | missing |
| reCAPTCHA / bot protection | no | no | rate limiting on auth/write/webhook only |
| Analytics (GA/GTM) | no | no | missing |
| File storage | local disk (`App_Data/uploads`) | path in appsettings (`Rently:UploadsPath`) | magic-byte validation JPEG/PNG/WEBP/PDF |
| Database backup | yes (`/admin/settings/backup`) | yes | writes .bak to `Rently:BackupPath` |
