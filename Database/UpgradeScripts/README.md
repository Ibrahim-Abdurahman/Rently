# Upgrade scripts

Version 1 is the initial schema (`Schema/` + `Seed/`). Future changes go here as
`NNN-description.sql` (for example `002-add-listing-tags.sql`). Each script must:

1. Be idempotent where possible (`IF NOT EXISTS ...`).
2. End with `INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (N, N'...')`.
3. Be run in order, after a backup, during a maintenance window.

The application logs the current schema version at start-up.
New settings never need a script: missing keys are added with their defaults when the app starts.
