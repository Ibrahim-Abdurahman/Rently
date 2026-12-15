-- 008-multicurrency-tax.sql  (F-07)
-- Adds display currencies and per-country tax rates. Money is still stored and settled in AED;
-- currencies drive the shopfront price display only (manual rates). Idempotent.

IF OBJECT_ID('dbo.Currencies', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Currencies (
        Code          CHAR(3)       NOT NULL CONSTRAINT PK_Currencies PRIMARY KEY,
        NameEn        NVARCHAR(60)  NOT NULL,
        NameAr        NVARCHAR(60)  NULL,
        Symbol        NVARCHAR(8)   NOT NULL,
        DecimalPlaces TINYINT       NOT NULL CONSTRAINT DF_Currencies_Dp DEFAULT 2,
        RateToBase    DECIMAL(18,6) NOT NULL,
        IsBase        BIT           NOT NULL CONSTRAINT DF_Currencies_Base DEFAULT 0,
        IsActive      BIT           NOT NULL CONSTRAINT DF_Currencies_Active DEFAULT 1,
        SortOrder     INT           NOT NULL CONSTRAINT DF_Currencies_Sort DEFAULT 0,
        UpdatedUtc    DATETIME2     NULL,
        CONSTRAINT CK_Currencies_Rate CHECK (RateToBase > 0)
    );
END
GO

IF OBJECT_ID('dbo.TaxRates', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TaxRates (
        Country     NVARCHAR(60)  NOT NULL CONSTRAINT PK_TaxRates PRIMARY KEY,
        NameAr      NVARCHAR(60)  NULL,
        RatePercent DECIMAL(5,2)  NOT NULL CONSTRAINT DF_TaxRates_Rate DEFAULT 0,
        IsActive    BIT           NOT NULL CONSTRAINT DF_TaxRates_Active DEFAULT 1,
        SortOrder   INT           NOT NULL CONSTRAINT DF_TaxRates_Sort DEFAULT 0,
        CONSTRAINT CK_TaxRates_Rate CHECK (RatePercent >= 0 AND RatePercent <= 100)
    );
END
GO

-- Seed currencies (GCC + majors). Rates are indicative and admin-editable. AED is the base.
MERGE dbo.Currencies AS t
USING (VALUES
    ('AED', N'UAE Dirham',        N'درهم إماراتي', N'AED', 2, 1.000000, 1, 1),
    ('SAR', N'Saudi Riyal',       N'ريال سعودي',   N'SAR', 2, 0.980000, 0, 2),
    ('QAR', N'Qatari Riyal',      N'ريال قطري',    N'QAR', 2, 1.009000, 0, 3),
    ('OMR', N'Omani Rial',        N'ريال عماني',   N'OMR', 3, 9.540000, 0, 4),
    ('BHD', N'Bahraini Dinar',    N'دينار بحريني', N'BHD', 3, 9.740000, 0, 5),
    ('KWD', N'Kuwaiti Dinar',     N'دينار كويتي',  N'KWD', 3, 11.950000, 0, 6),
    ('USD', N'US Dollar',         N'دولار أمريكي', N'$',   2, 3.672500, 0, 7),
    ('EUR', N'Euro',              N'يورو',         N'€',   2, 3.950000, 0, 8),
    ('GBP', N'Pound Sterling',    N'جنيه إسترليني',N'£',   2, 4.630000, 0, 9),
    ('INR', N'Indian Rupee',      N'روبية هندية',  N'₹',   2, 0.044000, 0, 10)
) AS s (Code, NameEn, NameAr, Symbol, DecimalPlaces, RateToBase, IsBase, SortOrder)
    ON t.Code = s.Code
WHEN NOT MATCHED THEN
    INSERT (Code, NameEn, NameAr, Symbol, DecimalPlaces, RateToBase, IsBase, IsActive, SortOrder, UpdatedUtc)
    VALUES (s.Code, s.NameEn, s.NameAr, s.Symbol, s.DecimalPlaces, s.RateToBase, s.IsBase, 1, s.SortOrder, SYSUTCDATETIME());
GO

-- Seed per-country tax rates. All editable from Settings -> Tax.
MERGE dbo.TaxRates AS t
USING (VALUES
    (N'United Arab Emirates', N'الإمارات العربية المتحدة',  5.00, 1),
    (N'Saudi Arabia',         N'السعودية',                 15.00, 2),
    (N'Bahrain',              N'البحرين',                  10.00, 3),
    (N'Oman',                 N'عمان',                      5.00, 4),
    (N'Qatar',                N'قطر',                       0.00, 5),
    (N'Kuwait',               N'الكويت',                    0.00, 6),
    (N'United States',        N'الولايات المتحدة',          0.00, 7),
    (N'United Kingdom',       N'المملكة المتحدة',           0.00, 8),
    (N'Eurozone',             N'منطقة اليورو',              0.00, 9),
    (N'India',                N'الهند',                     0.00, 10)
) AS s (Country, NameAr, RatePercent, SortOrder)
    ON t.Country = s.Country
WHEN NOT MATCHED THEN
    INSERT (Country, NameAr, RatePercent, IsActive, SortOrder)
    VALUES (s.Country, s.NameAr, s.RatePercent, 1, s.SortOrder);
GO

-- Operating country selects the VAT rate used at checkout (mirrored into pricing.vatRate by the admin Tax page).
IF NOT EXISTS (SELECT 1 FROM dbo.SystemSettings WHERE [Key] = N'pricing.operatingCountry')
    INSERT INTO dbo.SystemSettings ([Key], Category, Value, IsSecret, UpdatedUtc)
    VALUES (N'pricing.operatingCountry', N'pricing', N'United Arab Emirates', 0, SYSUTCDATETIME());
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersions WHERE Version = 8) INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (8, N'Display currencies and per-country tax rates');
GO
