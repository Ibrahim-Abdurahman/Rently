# Upgrade scripts

Version 1 is the initial schema (`Schema/` + `Seed/`). Future changes go here as
`NNN-description.sql` (for example `002-add-listing-tags.sql`). Each script must:

1. Be idempotent where possible (`IF NOT EXISTS ...`).
2. End with `INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (N, N'...')`.
3. Be run in order, after a backup, during a maintenance window.

4. Be saved as **UTF-8 with BOM** and run with `sqlcmd -f 65001` (or SSMS). Several scripts contain Arabic text,
   currency symbols and dashes; without UTF-8 input sqlcmd stores them as garbage (that is what 009 repairs).

Example: `sqlcmd -S <server> -d Rently -U <user> -P <pw> -C -b -f 65001 -i 010-markets.sql`

The application logs the current schema version at start-up.
New settings never need a script: missing keys are added with their defaults when the app starts.
