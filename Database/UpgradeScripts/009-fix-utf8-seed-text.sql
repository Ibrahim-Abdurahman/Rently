-- 009: Repair non-ASCII seed text (Arabic names, currency symbols, dashes) that scripts 005–008 inserted as
-- mojibake when they were run with sqlcmd without UTF-8 input (-f 65001). Idempotent: it simply sets the
-- intended values. Run this file WITH `sqlcmd -f 65001` (all scripts now carry a UTF-8 BOM so sqlcmd detects it).
SET NOCOUNT ON;
GO

-- Emirates (006)
UPDATE e SET NameAr = v.NameAr
FROM dbo.Emirates e JOIN (VALUES
    (N'Abu Dhabi',      N'أبوظبي'),
    (N'Dubai',          N'دبي'),
    (N'Sharjah',        N'الشارقة'),
    (N'Ajman',          N'عجمان'),
    (N'Umm Al Quwain',  N'أم القيوين'),
    (N'Ras Al Khaimah', N'رأس الخيمة'),
    (N'Fujairah',       N'الفجيرة')) AS v (NameEn, NameAr) ON v.NameEn = e.NameEn;
PRINT 'Emirates Arabic names repaired.';
GO

-- Currencies (008): Arabic names and the non-ASCII symbols
UPDATE c SET NameAr = v.NameAr, Symbol = v.Symbol
FROM dbo.Currencies c JOIN (VALUES
    ('AED', N'درهم إماراتي',  N'AED'),
    ('SAR', N'ريال سعودي',    N'SAR'),
    ('QAR', N'ريال قطري',     N'QAR'),
    ('OMR', N'ريال عماني',    N'OMR'),
    ('BHD', N'دينار بحريني',  N'BHD'),
    ('KWD', N'دينار كويتي',   N'KWD'),
    ('USD', N'دولار أمريكي',  N'$'),
    ('EUR', N'يورو',          N'€'),
    ('GBP', N'جنيه إسترليني', N'£'),
    ('INR', N'روبية هندية',   N'₹')) AS v (Code, NameAr, Symbol) ON v.Code = c.Code;
PRINT 'Currency names and symbols repaired.';
GO

-- Tax rates / markets (008)
UPDATE t SET NameAr = v.NameAr
FROM dbo.TaxRates t JOIN (VALUES
    (N'United Arab Emirates', N'الإمارات العربية المتحدة'),
    (N'Saudi Arabia',         N'السعودية'),
    (N'Bahrain',              N'البحرين'),
    (N'Oman',                 N'عمان'),
    (N'Qatar',                N'قطر'),
    (N'Kuwait',               N'الكويت'),
    (N'United States',        N'الولايات المتحدة'),
    (N'United Kingdom',       N'المملكة المتحدة'),
    (N'Eurozone',             N'منطقة اليورو'),
    (N'India',                N'الهند')) AS v (Country, NameAr) ON v.Country = t.Country;
PRINT 'Country Arabic names repaired.';
GO

-- Notification templates (007): the en dashes in subjects/bodies
UPDATE dbo.NotificationTemplates SET Body = N'{{item}} – new pickup {{pickup}}.'
 WHERE EventKey = N'booking.rescheduled' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'en';
UPDATE dbo.NotificationTemplates SET Body = N'{{item}} – new pickup {{pickup}}, return {{return}}.'
 WHERE EventKey = N'booking.rescheduled_owner' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'en';
UPDATE dbo.NotificationTemplates SET Subject = N'Booking {{booking_ref}} cancelled – full refund'
 WHERE EventKey = N'booking.owner_noshow' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'en';
PRINT 'Notification template text repaired.';
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersions WHERE Version = 9)
    INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (9, N'Repair UTF-8 seed text from scripts 005-008');
GO
