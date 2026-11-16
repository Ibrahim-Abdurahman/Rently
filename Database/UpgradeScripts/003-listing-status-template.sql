/* 003 – Notification sent to a member when staff hide or suspend a listing (previously the "not approved" message was reused).
   Only needed for databases created before this change (new installs already include it). Safe to run more than once. */
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'listing.status_changed' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'en')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy)
    VALUES (N'listing.status_changed', N'In-app', N'Member', N'en', N'Listing hidden or suspended', N'{{item}} is now {{status}}', N'Rently changed the status of your listing. Reason: {{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'listing.status_changed' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy)
    VALUES (N'listing.status_changed', N'In-app', N'Member', N'ar', N'listing.status_changed (Arabic)', N'تم تغيير حالة {{item}}', N'غيّرت Rently حالة إعلانك. السبب: {{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersions WHERE Version = 3) INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (3, N'Listing status-changed notification template');
COMMIT;
