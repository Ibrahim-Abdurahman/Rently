-- 010: Markets. A customer's country decides the currency they see, book and pay in, and the tax rate applied at
-- checkout. The ledger (Bookings/Payments amounts, payouts, reports) stays in the base currency (AED); the charge
-- currency and the rate frozen at booking time are stored alongside. Idempotent.
SET NOCOUNT ON;
GO

-- Each country (market) trades in one currency.
IF COL_LENGTH('dbo.TaxRates', 'CurrencyCode') IS NULL
BEGIN
    ALTER TABLE dbo.TaxRates ADD CurrencyCode CHAR(3) NOT NULL CONSTRAINT DF_TaxRates_Currency DEFAULT 'AED';
    PRINT 'Added TaxRates.CurrencyCode.';
END
GO

UPDATE t SET CurrencyCode = v.Code
FROM dbo.TaxRates t JOIN (VALUES
    (N'United Arab Emirates', 'AED'), (N'Saudi Arabia', 'SAR'), (N'Bahrain', 'BHD'), (N'Oman', 'OMR'), (N'Qatar', 'QAR'),
    (N'Kuwait', 'KWD'), (N'United States', 'USD'), (N'United Kingdom', 'GBP'), (N'Eurozone', 'EUR'), (N'India', 'INR')) AS v (Country, Code)
    ON v.Country = t.Country
WHERE t.CurrencyCode = 'AED' AND v.Code <> 'AED' AND EXISTS (SELECT 1 FROM dbo.Currencies c WHERE c.Code = v.Code);
PRINT 'Market currencies set.';
GO

-- What the customer was charged in, at which rate, under which country's tax rules.
IF COL_LENGTH('dbo.Bookings', 'ChargeCurrency') IS NULL
    ALTER TABLE dbo.Bookings ADD ChargeCurrency CHAR(3) NULL, ChargeFxRate DECIMAL(18,6) NULL, TaxCountry NVARCHAR(60) NULL;
GO
-- Existing bookings were all charged in the base currency under the operating country's rules.
UPDATE b SET ChargeCurrency = b.Currency, ChargeFxRate = 1, TaxCountry = (SELECT TOP 1 Value FROM dbo.SystemSettings WHERE [Key] = N'pricing.operatingCountry')
FROM dbo.Bookings b WHERE b.ChargeCurrency IS NULL;
PRINT 'Bookings charge columns ready.';
GO

IF COL_LENGTH('dbo.Payments', 'ChargeCurrency') IS NULL
    ALTER TABLE dbo.Payments ADD ChargeCurrency CHAR(3) NULL, ChargeAmount DECIMAL(18,2) NULL;
GO
UPDATE dbo.Payments SET ChargeCurrency = Currency, ChargeAmount = Amount WHERE ChargeCurrency IS NULL;
PRINT 'Payments charge columns ready.';
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersions WHERE Version = 10)
    INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (10, N'Markets: country selects currency and tax; charge currency stored on bookings and payments');
GO
