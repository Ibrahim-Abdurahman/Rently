# Rently — database setup

SQL Server 2019 or later. All data access uses ADO.NET (`Microsoft.Data.SqlClient`) with parameterised SQL.

## Scripts

| Order | File | Purpose |
|---|---|---|
| 1 | `Database/CreateDatabase.sql` | Creates the `Rently` database (READ_COMMITTED_SNAPSHOT on, FULL recovery) and a least-privilege `rently_app` login/user. **Replace the placeholder password before running.** |
| 2 | `Database/Schema/01-Tables.sql` | 89 tables with primary/foreign keys, CHECK constraints and defaults. |
| 3 | `Database/Schema/02-Indexes-Triggers-Views.sql` | Indexes; append-only triggers for `AuditLogs`, `CommissionTransactions`, `DepositTransactions`, `BookingStatusHistory`; `EmailLogs` and `SMSLogs` views. |
| 4 | `Database/Seed/01-Seed.sql` | Reference data only: schema version, setup state, 162 permissions, 6 roles, 13 categories with subcategories, 5% commission rate, notification templates, website pages, homepage sections, FAQ, footer links. |
| 5 | `Database/Seed/02-Arabic.sql` | Arabic names for categories and subcategories, Arabic website pages, homepage sections, FAQ, footer links and Arabic notification templates for customers and members. |
| — | `Database/Install.sql` | Runs 1–5 with `sqlcmd` (`sqlcmd -S . -E -i Install.sql` from the `Database` folder). |
| — | `Database/UpgradeScripts/` | `002-arabic.sql` adds the Arabic columns to a database created before the Arabic release (new installs already have them), then run `Seed/02-Arabic.sql`. |

Settings are **not** seeded by SQL: the application inserts any missing setting with its default at start-up, so new
settings never need a script.

## Permissions for the application account

`CreateDatabase.sql` grants `db_datareader`, `db_datawriter`, `EXECUTE` (needed for `sp_getapplock`, used to stop
double bookings) and `VIEW DATABASE STATE` (system information page). The app never needs `db_owner`.
To enable the in-app "Run backup now" button also add `db_backupoperator` and set `Rently:BackupPath` to a folder the
SQL Server service account can write to.

## Conventions

* All dates are `datetime2` in **UTC**; the UI converts to the configured time zone (default Asia/Dubai).
* Money is `decimal(18,2)` AED; rates are `decimal(5,2)`.
* Soft deletes use `IsDeleted`; financial and audit tables are append-only.
* Bookings store their own snapshot of price, VAT, commission rate and amount, member earning, terms and pickup details,
  so later changes to settings or listings never alter existing bookings.

## Key tables

* **Users / StaffAccounts / UserSessions** – customers and members vs staff are separate; every login creates a server-side session row checked on each request.
* **Listings / ListingImages / AvailabilityBlocks** – one availability table holds bookings, checkout reservations, owner blocks and maintenance, so overlap checks are a single indexed query.
* **Bookings / BookingStatusHistory / BookingTermsSnapshots / BookingHandoverRecords / BookingExtensions**
* **Payments / PaymentTransactions / WebhookEvents / Refunds / InvoiceRecords**
* **SecurityDeposits / DepositTransactions** – deposits are liabilities, never revenue.
* **CommissionRates / CommissionTransactions / MemberEarnings / MemberPayouts / FinancialAdjustments**
* **Disputes / DisputeEvidence / DisputeResolutions**, **Reviews**, **Conversations / Messages**
* **NotificationTemplates / Notifications / NotificationDeliveryLogs** (email/SMS outbox)
* **WebsitePages / WebsitePageVersions / HomepageSections / HomepageBanners / Promotions / Faq / FooterLinks**
* **SystemSettings / SettingHistory / AuditLogs / SecurityEvents / BackupHistory**

## Backups

Take full backups daily and log backups every 15–60 minutes (FULL recovery). Also back up `App_Data/keys`
(data-protection keys) and the uploads folder — a database restore without the keys cannot decrypt stored gateway
secrets or member IBANs.

## Resetting a development database

```sql
USE master; ALTER DATABASE Rently SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE Rently;
```
Then run the scripts again and delete `Rently/App_Data/setup-token.txt` so a new setup code is generated.
