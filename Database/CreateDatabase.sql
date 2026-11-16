/* =====================================================================
   Rently — create the database and an application login.
   Run in SQL Server Management Studio (SSMS) or sqlcmd as a sysadmin.
   1. Change the password below (it is a placeholder, not a default).
   2. Run this script, then Schema/01-Tables.sql, Schema/02-Indexes-Triggers-Views.sql
      and Seed/01-Seed.sql against the new database (or run Install.sql with sqlcmd).
   ===================================================================== */
IF DB_ID(N'Rently') IS NULL
BEGIN
    CREATE DATABASE Rently;
END
GO
ALTER DATABASE Rently SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
GO
ALTER DATABASE Rently SET RECOVERY FULL;
GO

/* Least-privilege application login (SQL authentication). Skip this block if you use Windows/IIS AppPool identity. */
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'rently_app')
BEGIN
    -- !!! Replace the password before running. Never use this placeholder in any environment. !!!
    CREATE LOGIN rently_app WITH PASSWORD = N'REPLACE_WITH_A_LONG_RANDOM_PASSWORD_!2026', CHECK_POLICY = ON;
END
GO
USE Rently;
GO
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'rently_app')
    CREATE USER rently_app FOR LOGIN rently_app;
GO
ALTER ROLE db_datareader ADD MEMBER rently_app;
ALTER ROLE db_datawriter ADD MEMBER rently_app;
GRANT EXECUTE TO rently_app;           -- sp_getapplock is used for booking concurrency
GRANT VIEW DATABASE STATE TO rently_app; -- system information page (database size)
GO
/* Optional: allow the in-app "Run backup now" button. Requires a backup folder the SQL Server service account can write to.
   ALTER ROLE db_backupoperator ADD MEMBER rently_app; */
