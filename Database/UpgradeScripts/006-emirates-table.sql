-- QA F-10: admin-managed Emirates table unifying the public dropdowns and admin filters.
-- Idempotent: safe to re-run. Seeds the 7 UAE emirates (EN+AR) and mirrors active names into the
-- 'locations.emirates' setting so existing code paths keep working.
SET NOCOUNT ON;

IF OBJECT_ID(N'dbo.Emirates', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Emirates (
        EmirateId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Emirates PRIMARY KEY,
        NameEn      NVARCHAR(80)  NOT NULL CONSTRAINT UQ_Emirates_NameEn UNIQUE,
        NameAr      NVARCHAR(80)  NULL,
        SortOrder   INT NOT NULL CONSTRAINT DF_Emirates_Sort DEFAULT 0,
        IsActive    BIT NOT NULL CONSTRAINT DF_Emirates_Active DEFAULT 1
    );
    PRINT 'Created dbo.Emirates.';
END

IF NOT EXISTS (SELECT 1 FROM dbo.Emirates)
BEGIN
    INSERT INTO dbo.Emirates (NameEn, NameAr, SortOrder, IsActive) VALUES
        (N'Abu Dhabi',      N'أبوظبي',        1, 1),
        (N'Dubai',          N'دبي',           2, 1),
        (N'Sharjah',        N'الشارقة',       3, 1),
        (N'Ajman',          N'عجمان',         4, 1),
        (N'Umm Al Quwain',  N'أم القيوين',    5, 1),
        (N'Ras Al Khaimah', N'رأس الخيمة',    6, 1),
        (N'Fujairah',       N'الفجيرة',       7, 1);
    PRINT 'Seeded 7 UAE emirates.';
END

-- Mirror active emirate names (in sort order) into the setting used by existing reads.
DECLARE @csv NVARCHAR(MAX);
SELECT @csv = STRING_AGG(NameEn, N'|') WITHIN GROUP (ORDER BY SortOrder, NameEn) FROM dbo.Emirates WHERE IsActive = 1;
IF EXISTS (SELECT 1 FROM dbo.SystemSettings WHERE [Key] = N'locations.emirates')
    UPDATE dbo.SystemSettings SET Value = @csv, UpdatedUtc = SYSUTCDATETIME() WHERE [Key] = N'locations.emirates';
ELSE
    INSERT INTO dbo.SystemSettings ([Key], Category, Value, IsSecret, UpdatedBy) VALUES (N'locations.emirates', N'locations', @csv, 0, N'System');
PRINT 'Synced locations.emirates setting.';

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersions WHERE Version = 6) INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (6, N'Emirates table and admin-managed served areas');
GO
