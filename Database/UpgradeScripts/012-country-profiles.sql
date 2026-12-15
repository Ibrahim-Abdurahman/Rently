-- 012: Country-aware platform. Members in countries without IBANs (US, India, Bangladesh) give an account number plus a
-- routing / IFSC code, stored in BankCode. Document types are now stored generically ("National ID (front)") and shown with
-- the operating country's document name; existing "Emirates ID" rows stay valid. Idempotent.
SET NOCOUNT ON;
GO
IF COL_LENGTH('dbo.MemberPayoutAccounts', 'BankCode') IS NULL
    ALTER TABLE dbo.MemberPayoutAccounts ADD BankCode NVARCHAR(20) NULL;
IF COL_LENGTH('dbo.MemberApplications', 'BankCode') IS NULL
    ALTER TABLE dbo.MemberApplications ADD BankCode NVARCHAR(20) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersions WHERE Version = 12)
    INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (12, N'Country profiles: bank code for non-IBAN countries; generic ID document types');
GO
