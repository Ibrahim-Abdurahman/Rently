# Database backup

`Rently-live-2026-11-16.bak` is a full SQL Server backup of the live demo database (https://rently.x1980.com) taken on 16 Nov 2026.

- Schema version 4 (includes `UpgradeScripts/004-case-replies.sql`).
- Demo data only: every account is `@rently.test` (password `Demo@2026`). No SMTP, SMS or Stripe secrets are stored.
- Uploaded photos are files on disk (`App_Data/uploads`), not in the database, so they are not part of this backup.
- Requires SQL Server 2022 or later (made with SQL Server 2022, compressed).

## Restore

```sql
RESTORE FILELISTONLY FROM DISK = N'C:\path\Rently-live-2026-11-16.bak';  -- logical names: RentlyBackup, RentlyBackup_log

RESTORE DATABASE Rently FROM DISK = N'C:\path\Rently-live-2026-11-16.bak'
WITH MOVE 'RentlyBackup'     TO N'C:\SQLData\Rently.mdf',
     MOVE 'RentlyBackup_log' TO N'C:\SQLData\Rently_log.ldf';
```

Then point `ConnectionStrings:Rently` at the restored database. To start with an empty database instead, run `Database/Install.sql`.
