-- 011: Platform currency. The admin now picks the platform (base) currency on Settings > General; every other rate is
-- re-expressed against it. Adds Bangladesh (BDT) so the supported set is AED, USD, INR, QAR, SAR, OMR, BDT (plus the
-- GCC/EU/UK set already seeded), and gives India its GST rate where it was still 0. Idempotent.
SET NOCOUNT ON;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Currencies WHERE Code = 'BDT')
BEGIN
    INSERT INTO dbo.Currencies (Code, NameEn, NameAr, Symbol, DecimalPlaces, RateToBase, IsBase, IsActive, SortOrder, UpdatedUtc)
    VALUES ('BDT', N'Bangladeshi Taka', N'تاكا بنغلاديشية', N'৳', 2,
            -- 1 BDT in the current base: 0.0301 AED, re-expressed if the base is no longer AED.
            CASE WHEN EXISTS (SELECT 1 FROM dbo.Currencies WHERE Code = 'AED' AND IsBase = 1) THEN 0.030100
                 ELSE ROUND(0.030100 * ISNULL((SELECT RateToBase FROM dbo.Currencies WHERE Code = 'AED'), 1), 6) END,
            0, 1, 11, SYSUTCDATETIME());
    PRINT 'Added BDT.';
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.TaxRates WHERE Country = N'Bangladesh')
BEGIN
    INSERT INTO dbo.TaxRates (Country, NameAr, RatePercent, CurrencyCode, IsActive, SortOrder) VALUES (N'Bangladesh', N'بنغلاديش', 15.00, 'BDT', 1, 11);
    PRINT 'Added Bangladesh (15% VAT, BDT).';
END
GO

-- India charges 18% GST on rentals; the seed had 0.
UPDATE dbo.TaxRates SET RatePercent = 18.00 WHERE Country = N'India' AND RatePercent = 0;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersions WHERE Version = 11)
    INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (11, N'Platform currency selectable in admin; Bangladesh/BDT; India GST');
GO
