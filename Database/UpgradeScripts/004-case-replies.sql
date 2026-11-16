/* 004 – Staff can reply to a customer's support case, and the customer is told when the case is resolved.
   Adds the notification templates for both. Only needed for databases created before this change
   (new installs already include it). Safe to run more than once. */
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @t TABLE (EventKey NVARCHAR(80), Channel NVARCHAR(20), Language NVARCHAR(5), Name NVARCHAR(150), Subject NVARCHAR(200), Body NVARCHAR(MAX));
INSERT INTO @t VALUES
 (N'case.reply',    N'In-app', N'en', N'Support case reply',    N'Rently replied to case {{case_ref}}', N'{{message}}'),
 (N'case.reply',    N'Email',  N'en', N'Support case reply',    N'Rently replied to case {{case_ref}}', N'Hi {{name}},

Our support team replied to your case {{case_ref}}:

{{message}}

You can see the case under Claims and issues in your account: {{site_url}}/customer/issues'),
 (N'case.reply',    N'In-app', N'ar', N'case.reply (Arabic)',   N'ردّت Rently على الحالة {{case_ref}}', N'{{message}}'),
 (N'case.reply',    N'Email',  N'ar', N'case.reply (Arabic)',   N'ردّت Rently على الحالة {{case_ref}}', N'مرحباً {{name}}،

ردّ فريق الدعم على حالتك {{case_ref}}:

{{message}}

يمكنك متابعة الحالة من قسم المطالبات والمشكلات في حسابك: {{site_url}}/customer/issues'),
 (N'case.resolved', N'In-app', N'en', N'Support case resolved', N'Case {{case_ref}} resolved', N'{{resolution}}'),
 (N'case.resolved', N'Email',  N'en', N'Support case resolved', N'Case {{case_ref}} resolved', N'Hi {{name}},

Your support case {{case_ref}} has been resolved:

{{resolution}}

If something is still wrong, report it again from the booking page: {{site_url}}/customer/issues'),
 (N'case.resolved', N'In-app', N'ar', N'case.resolved (Arabic)', N'تم حل الحالة {{case_ref}}', N'{{resolution}}'),
 (N'case.resolved', N'Email',  N'ar', N'case.resolved (Arabic)', N'تم حل الحالة {{case_ref}}', N'مرحباً {{name}}،

تم حل حالة الدعم {{case_ref}}:

{{resolution}}

إذا كانت المشكلة مستمرة، أبلغ عنها مرة أخرى من صفحة الحجز: {{site_url}}/customer/issues');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy)
SELECT t.EventKey, t.Channel, N'Customer', t.Language, t.Name, t.Subject, t.Body, N'System' FROM @t t
WHERE NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates n WHERE n.EventKey = t.EventKey AND n.Channel = t.Channel AND n.Audience = N'Customer' AND n.Language = t.Language);
IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersions WHERE Version = 4) INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (4, N'Support case reply and resolved notifications');
COMMIT;
