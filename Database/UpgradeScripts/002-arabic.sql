/* 002 – Arabic for the public site and the customer/member portals.
   Only needed for databases created from version 1 scripts before this change (new installs already include it). */
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH('dbo.Categories', 'NameAr') IS NULL ALTER TABLE dbo.Categories ADD NameAr NVARCHAR(80) NULL, DescriptionAr NVARCHAR(400) NULL;
IF COL_LENGTH('dbo.Subcategories', 'NameAr') IS NULL ALTER TABLE dbo.Subcategories ADD NameAr NVARCHAR(80) NULL;
IF COL_LENGTH('dbo.WebsitePages', 'TitleAr') IS NULL ALTER TABLE dbo.WebsitePages ADD TitleAr NVARCHAR(150) NULL, IntroAr NVARCHAR(500) NULL, BodyAr NVARCHAR(MAX) NULL;
IF COL_LENGTH('dbo.HomepageSections', 'TitleAr') IS NULL ALTER TABLE dbo.HomepageSections ADD TitleAr NVARCHAR(150) NULL, SubtitleAr NVARCHAR(300) NULL;
IF COL_LENGTH('dbo.HomepageBanners', 'TitleAr') IS NULL ALTER TABLE dbo.HomepageBanners ADD TitleAr NVARCHAR(120) NULL, SubtitleAr NVARCHAR(300) NULL;
IF COL_LENGTH('dbo.Faq', 'QuestionAr') IS NULL ALTER TABLE dbo.Faq ADD QuestionAr NVARCHAR(300) NULL, AnswerAr NVARCHAR(2000) NULL;
IF COL_LENGTH('dbo.FooterLinks', 'LabelAr') IS NULL ALTER TABLE dbo.FooterLinks ADD LabelAr NVARCHAR(60) NULL;
IF COL_LENGTH('dbo.NotificationTemplates', 'Language') IS NULL
    ALTER TABLE dbo.NotificationTemplates ADD Language NVARCHAR(5) NOT NULL CONSTRAINT DF_Templates_Language DEFAULT N'en'
        CONSTRAINT CK_Templates_Language CHECK (Language IN (N'en', N'ar'));
IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersions WHERE Version = 2) INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (2, N'Arabic content columns and template language');
COMMIT TRANSACTION;
/* Then run Seed/02-Arabic.sql to load the Arabic text. */
