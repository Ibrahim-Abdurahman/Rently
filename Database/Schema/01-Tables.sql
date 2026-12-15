/* =====================================================================
   Rently — schema (SQL Server 2019+). All timestamps are UTC (datetime2).
   Money: decimal(18,2). Rates: decimal(5,2). Soft delete via IsDeleted.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ---------- Platform ---------- */
CREATE TABLE dbo.SchemaVersions (
    Version       INT           NOT NULL CONSTRAINT PK_SchemaVersions PRIMARY KEY,
    Description   NVARCHAR(200) NOT NULL,
    AppliedUtc    DATETIME2     NOT NULL CONSTRAINT DF_SchemaVersions_Applied DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.SetupState (
    Id             TINYINT   NOT NULL CONSTRAINT PK_SetupState PRIMARY KEY CONSTRAINT CK_SetupState_Single CHECK (Id = 1),
    IsInitialized  BIT       NOT NULL CONSTRAINT DF_SetupState_Init DEFAULT 0,
    InitializedUtc DATETIME2 NULL
);
CREATE TABLE dbo.SystemSettings (
    [Key]        NVARCHAR(100)  NOT NULL CONSTRAINT PK_SystemSettings PRIMARY KEY,
    Category     NVARCHAR(50)   NOT NULL,
    Value        NVARCHAR(MAX)  NULL,
    IsSecret     BIT            NOT NULL CONSTRAINT DF_SystemSettings_Secret DEFAULT 0,
    UpdatedUtc   DATETIME2      NOT NULL CONSTRAINT DF_SystemSettings_Updated DEFAULT SYSUTCDATETIME(),
    UpdatedBy    NVARCHAR(120)  NULL
);
CREATE TABLE dbo.SettingHistory (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SettingHistory PRIMARY KEY,
    [Key]       NVARCHAR(100) NOT NULL,
    OldValue    NVARCHAR(MAX) NULL,
    NewValue    NVARCHAR(MAX) NULL,
    ChangedBy   NVARCHAR(120) NULL,
    ChangedUtc  DATETIME2     NOT NULL CONSTRAINT DF_SettingHistory_Changed DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.StoredFiles (
    FileId        UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_StoredFiles PRIMARY KEY,
    Purpose       NVARCHAR(30)  NOT NULL,
    OwnerUserId   INT           NULL,
    OwnerStaffId  INT           NULL,
    OriginalName  NVARCHAR(200) NOT NULL,
    ContentType   NVARCHAR(100) NOT NULL,
    SizeBytes     BIGINT        NOT NULL,
    StoragePath   NVARCHAR(300) NOT NULL,
    Sha256        CHAR(64)      NOT NULL,
    IsPrivate     BIT           NOT NULL,
    Width         INT           NULL,
    Height        INT           NULL,
    CreatedUtc    DATETIME2     NOT NULL CONSTRAINT DF_StoredFiles_Created DEFAULT SYSUTCDATETIME(),
    IsDeleted     BIT           NOT NULL CONSTRAINT DF_StoredFiles_Deleted DEFAULT 0
);
CREATE TABLE dbo.IdempotencyKeys (
    Scope       NVARCHAR(50)  NOT NULL,
    [Key]       NVARCHAR(100) NOT NULL,
    ResultRef   NVARCHAR(100) NULL,
    CreatedUtc  DATETIME2     NOT NULL CONSTRAINT DF_Idem_Created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_IdempotencyKeys PRIMARY KEY (Scope, [Key])
);
GO

/* ---------- Staff, roles, permissions ---------- */
CREATE TABLE dbo.Roles (
    RoleId            INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Roles PRIMARY KEY,
    Name              NVARCHAR(60)  NOT NULL CONSTRAINT UQ_Roles_Name UNIQUE,
    Description       NVARCHAR(300) NULL,
    IsSystem          BIT NOT NULL CONSTRAINT DF_Roles_System DEFAULT 0,
    IsSuperAdmin      BIT NOT NULL CONSTRAINT DF_Roles_Super DEFAULT 0,
    RestrictFinancial BIT NOT NULL CONSTRAINT DF_Roles_RF DEFAULT 0,
    RestrictSensitive BIT NOT NULL CONSTRAINT DF_Roles_RS DEFAULT 0,
    CreatedUtc        DATETIME2 NOT NULL CONSTRAINT DF_Roles_Created DEFAULT SYSUTCDATETIME(),
    IsDeleted         BIT NOT NULL CONSTRAINT DF_Roles_Deleted DEFAULT 0
);
CREATE TABLE dbo.Permissions (
    PermissionId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Permissions PRIMARY KEY,
    Code         NVARCHAR(80) NOT NULL CONSTRAINT UQ_Permissions_Code UNIQUE,
    Module       NVARCHAR(40) NOT NULL,
    Action       NVARCHAR(20) NOT NULL
);
CREATE TABLE dbo.RolePermissions (
    RoleId       INT NOT NULL CONSTRAINT FK_RolePermissions_Role REFERENCES dbo.Roles(RoleId),
    PermissionId INT NOT NULL CONSTRAINT FK_RolePermissions_Perm REFERENCES dbo.Permissions(PermissionId),
    CONSTRAINT PK_RolePermissions PRIMARY KEY (RoleId, PermissionId)
);
CREATE TABLE dbo.RentlyLocations (
    LocationId         INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_RentlyLocations PRIMARY KEY,
    Code               NVARCHAR(20)  NOT NULL CONSTRAINT UQ_RentlyLocations_Code UNIQUE,
    Name               NVARCHAR(120) NOT NULL,
    Address            NVARCHAR(300) NOT NULL,
    Emirate            NVARCHAR(40)  NOT NULL,
    Latitude           DECIMAL(9,6)  NULL,
    Longitude          DECIMAL(9,6)  NULL,
    Phone              NVARCHAR(30)  NOT NULL,
    Email              NVARCHAR(256) NULL,
    ManagerStaffId     INT           NULL,
    PickupInstructions NVARCHAR(1000) NULL,
    Status             NVARCHAR(20)  NOT NULL CONSTRAINT DF_RentlyLocations_Status DEFAULT N'Active' CONSTRAINT CK_RentlyLocations_Status CHECK (Status IN (N'Active', N'Inactive')),
    CreatedUtc         DATETIME2 NOT NULL CONSTRAINT DF_RentlyLocations_Created DEFAULT SYSUTCDATETIME(),
    UpdatedUtc         DATETIME2 NULL,
    IsDeleted          BIT NOT NULL CONSTRAINT DF_RentlyLocations_Deleted DEFAULT 0
);
CREATE TABLE dbo.RentlyLocationHours (
    LocationId INT     NOT NULL CONSTRAINT FK_LocationHours_Location REFERENCES dbo.RentlyLocations(LocationId),
    DayOfWeek  TINYINT NOT NULL CONSTRAINT CK_LocationHours_Day CHECK (DayOfWeek BETWEEN 0 AND 6),
    OpensAt    TIME(0) NULL,
    ClosesAt   TIME(0) NULL,
    IsClosed   BIT     NOT NULL CONSTRAINT DF_LocationHours_Closed DEFAULT 0,
    CONSTRAINT PK_RentlyLocationHours PRIMARY KEY (LocationId, DayOfWeek)
);
CREATE TABLE dbo.StaffAccounts (
    StaffId            INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_StaffAccounts PRIMARY KEY,
    Email              NVARCHAR(256) NOT NULL,
    EmailNormalized    NVARCHAR(256) NOT NULL CONSTRAINT UQ_Staff_Email UNIQUE,
    FullName           NVARCHAR(120) NOT NULL,
    Mobile             NVARCHAR(30)  NULL,
    JobTitle           NVARCHAR(120) NULL,
    PasswordHash       NVARCHAR(100) NOT NULL,
    RoleId             INT NOT NULL CONSTRAINT FK_Staff_Role REFERENCES dbo.Roles(RoleId),
    LocationId         INT NULL CONSTRAINT FK_Staff_Location REFERENCES dbo.RentlyLocations(LocationId),
    Status             NVARCHAR(20) NOT NULL CONSTRAINT DF_Staff_Status DEFAULT N'Active' CONSTRAINT CK_Staff_Status CHECK (Status IN (N'Active', N'Disabled')),
    RestrictFinancial  BIT NOT NULL CONSTRAINT DF_Staff_RF DEFAULT 0,
    RestrictSensitive  BIT NOT NULL CONSTRAINT DF_Staff_RS DEFAULT 0,
    MustChangePassword BIT NOT NULL CONSTRAINT DF_Staff_MCP DEFAULT 0,
    SecurityStamp      UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_Staff_Stamp DEFAULT NEWID(),
    FailedLoginCount   INT NOT NULL CONSTRAINT DF_Staff_Failed DEFAULT 0,
    LockoutEndUtc      DATETIME2 NULL,
    LastLoginUtc       DATETIME2 NULL,
    PasswordChangedUtc DATETIME2 NULL,
    ProfileFileId      UNIQUEIDENTIFIER NULL,
    CreatedUtc         DATETIME2 NOT NULL CONSTRAINT DF_Staff_Created DEFAULT SYSUTCDATETIME(),
    UpdatedUtc         DATETIME2 NULL,
    IsDeleted          BIT NOT NULL CONSTRAINT DF_Staff_Deleted DEFAULT 0
);
ALTER TABLE dbo.RentlyLocations ADD CONSTRAINT FK_RentlyLocations_Manager FOREIGN KEY (ManagerStaffId) REFERENCES dbo.StaffAccounts(StaffId);
GO

/* ---------- Users ---------- */
CREATE TABLE dbo.Users (
    UserId             INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Users PRIMARY KEY,
    Email              NVARCHAR(256) NOT NULL,
    EmailNormalized    NVARCHAR(256) NOT NULL CONSTRAINT UQ_Users_Email UNIQUE,
    PasswordHash       NVARCHAR(100) NOT NULL,
    FullName           NVARCHAR(120) NOT NULL,
    Mobile             NVARCHAR(30)  NOT NULL,
    Country            NVARCHAR(60)  NOT NULL,
    Emirate            NVARCHAR(40)  NULL,
    DateOfBirth        DATE          NULL,
    PreferredLanguage  NVARCHAR(10)  NOT NULL CONSTRAINT DF_Users_Lang DEFAULT N'en',
    ProfileFileId      UNIQUEIDENTIFIER NULL,
    EmailVerified      BIT NOT NULL CONSTRAINT DF_Users_EV DEFAULT 0,
    MobileVerified     BIT NOT NULL CONSTRAINT DF_Users_MV DEFAULT 0,
    IdentityVerified   BIT NOT NULL CONSTRAINT DF_Users_IV DEFAULT 0,
    Status             NVARCHAR(30) NOT NULL CONSTRAINT DF_Users_Status DEFAULT N'Pending verification'
                       CONSTRAINT CK_Users_Status CHECK (Status IN (N'Active', N'Pending verification', N'Suspended', N'Blocked', N'Deactivated', N'Closed')),
    IsMember           BIT NOT NULL CONSTRAINT DF_Users_IsMember DEFAULT 0,
    TwoFactorEnabled   BIT NOT NULL CONSTRAINT DF_Users_2FA DEFAULT 0,
    LoginAlerts        BIT NOT NULL CONSTRAINT DF_Users_Alerts DEFAULT 1,
    SecurityStamp      UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_Users_Stamp DEFAULT NEWID(),
    FailedLoginCount   INT NOT NULL CONSTRAINT DF_Users_Failed DEFAULT 0,
    LockoutEndUtc      DATETIME2 NULL,
    LastLoginUtc       DATETIME2 NULL,
    PasswordChangedUtc DATETIME2 NULL,
    ClosureRequestedUtc DATETIME2 NULL,
    ClosureReason      NVARCHAR(300) NULL,
    InternalNotes      NVARCHAR(MAX) NULL,
    CreatedUtc         DATETIME2 NOT NULL CONSTRAINT DF_Users_Created DEFAULT SYSUTCDATETIME(),
    CreatedBy          NVARCHAR(120) NULL,
    UpdatedUtc         DATETIME2 NULL,
    UpdatedBy          NVARCHAR(120) NULL,
    IsDeleted          BIT NOT NULL CONSTRAINT DF_Users_Deleted DEFAULT 0
);
CREATE TABLE dbo.UserRoles (
    UserId INT NOT NULL CONSTRAINT FK_UserRoles_User REFERENCES dbo.Users(UserId),
    Role   NVARCHAR(30) NOT NULL CONSTRAINT CK_UserRoles_Role CHECK (Role IN (N'Customer', N'Member')),
    CONSTRAINT PK_UserRoles PRIMARY KEY (UserId, Role)
);
CREATE TABLE dbo.UserSessions (
    SessionId     UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_UserSessions PRIMARY KEY,
    UserId        INT NULL CONSTRAINT FK_Sessions_User REFERENCES dbo.Users(UserId),
    StaffId       INT NULL CONSTRAINT FK_Sessions_Staff REFERENCES dbo.StaffAccounts(StaffId),
    CreatedUtc    DATETIME2 NOT NULL CONSTRAINT DF_Sessions_Created DEFAULT SYSUTCDATETIME(),
    LastSeenUtc   DATETIME2 NOT NULL CONSTRAINT DF_Sessions_Seen DEFAULT SYSUTCDATETIME(),
    ExpiresUtc    DATETIME2 NOT NULL,
    RevokedUtc    DATETIME2 NULL,
    RevokeReason  NVARCHAR(60) NULL,
    Ip            NVARCHAR(64) NULL,
    UserAgent     NVARCHAR(300) NULL,
    CONSTRAINT CK_Sessions_Owner CHECK ((UserId IS NULL AND StaffId IS NOT NULL) OR (UserId IS NOT NULL AND StaffId IS NULL))
);
CREATE TABLE dbo.LoginAttempts (
    Id         BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_LoginAttempts PRIMARY KEY,
    Email      NVARCHAR(256) NOT NULL,
    IsStaff    BIT NOT NULL,
    Ip         NVARCHAR(64) NULL,
    Succeeded  BIT NOT NULL,
    Reason     NVARCHAR(60) NULL,
    CreatedUtc DATETIME2 NOT NULL CONSTRAINT DF_LoginAttempts_Created DEFAULT SYSUTCDATETIME()
);
/* Password reset, email verification, mobile OTP and staff reset tokens. Only a SHA-256 hash is stored. */
CREATE TABLE dbo.UserTokens (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_UserTokens PRIMARY KEY,
    UserId      INT NULL CONSTRAINT FK_Tokens_User REFERENCES dbo.Users(UserId),
    StaffId     INT NULL CONSTRAINT FK_Tokens_Staff REFERENCES dbo.StaffAccounts(StaffId),
    Purpose     NVARCHAR(30) NOT NULL CONSTRAINT CK_Tokens_Purpose CHECK (Purpose IN (N'EmailVerify', N'PasswordReset', N'MobileOtp', N'StaffPasswordReset', N'StaffTwoFactor', N'EmailChange')),
    TokenHash   CHAR(64) NOT NULL,
    Payload     NVARCHAR(300) NULL,
    Attempts    INT NOT NULL CONSTRAINT DF_Tokens_Attempts DEFAULT 0,
    ExpiresUtc  DATETIME2 NOT NULL,
    UsedUtc     DATETIME2 NULL,
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_Tokens_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.UserAddresses (
    AddressId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_UserAddresses PRIMARY KEY,
    UserId     INT NOT NULL CONSTRAINT FK_UserAddresses_User REFERENCES dbo.Users(UserId),
    Label      NVARCHAR(60)  NOT NULL,
    Line1      NVARCHAR(200) NOT NULL,
    Area       NVARCHAR(80)  NOT NULL,
    Emirate    NVARCHAR(40)  NOT NULL,
    IsDefault  BIT NOT NULL CONSTRAINT DF_UserAddresses_Default DEFAULT 0,
    IsDeleted  BIT NOT NULL CONSTRAINT DF_UserAddresses_Deleted DEFAULT 0
);
CREATE TABLE dbo.UserDocuments (
    DocumentId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_UserDocuments PRIMARY KEY,
    UserId       INT NOT NULL CONSTRAINT FK_UserDocuments_User REFERENCES dbo.Users(UserId),
    DocType      NVARCHAR(40) NOT NULL,
    FileId       UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_UserDocuments_File REFERENCES dbo.StoredFiles(FileId),
    Status       NVARCHAR(20) NOT NULL CONSTRAINT DF_UserDocuments_Status DEFAULT N'Under Review' CONSTRAINT CK_UserDocuments_Status CHECK (Status IN (N'Under Review', N'Verified', N'Rejected')),
    ExpiryDate   DATE NULL,
    ReviewedBy   INT NULL CONSTRAINT FK_UserDocuments_Staff REFERENCES dbo.StaffAccounts(StaffId),
    ReviewedUtc  DATETIME2 NULL,
    ReviewNote   NVARCHAR(300) NULL,
    CreatedUtc   DATETIME2 NOT NULL CONSTRAINT DF_UserDocuments_Created DEFAULT SYSUTCDATETIME(),
    IsDeleted    BIT NOT NULL CONSTRAINT DF_UserDocuments_Deleted DEFAULT 0
);
CREATE TABLE dbo.NotificationPreferences (
    UserId   INT NOT NULL CONSTRAINT FK_NotifPrefs_User REFERENCES dbo.Users(UserId),
    EventKey NVARCHAR(60) NOT NULL,
    Email    BIT NOT NULL, Sms BIT NOT NULL, InApp BIT NOT NULL,
    CONSTRAINT PK_NotificationPreferences PRIMARY KEY (UserId, EventKey)
);
GO

/* ---------- Members ---------- */
CREATE TABLE dbo.MemberApplications (
    ApplicationId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MemberApplications PRIMARY KEY,
    UserId          INT NOT NULL CONSTRAINT FK_MemberApps_User REFERENCES dbo.Users(UserId),
    DisplayName     NVARCHAR(60)  NOT NULL,
    Bio             NVARCHAR(600) NOT NULL,
    PickupAddress   NVARCHAR(300) NOT NULL,
    Emirate         NVARCHAR(40)  NOT NULL,
    PublicArea      NVARCHAR(80)  NOT NULL,
    IdType          NVARCHAR(40)  NOT NULL,
    IdNumberLast4   NVARCHAR(4)   NOT NULL,
    IdNumberHash    CHAR(64)      NOT NULL,
    IdExpiry        DATE          NOT NULL,
    BankName        NVARCHAR(60)  NOT NULL,
    AccountHolder   NVARCHAR(120) NOT NULL,
    IbanEncrypted   NVARCHAR(500) NOT NULL,
    IbanLast4       NVARCHAR(4)   NOT NULL,
    BankCode        NVARCHAR(20)  NULL,          -- routing / IFSC / sort code where the country doesn't use IBANs
    Status          NVARCHAR(20)  NOT NULL CONSTRAINT DF_MemberApps_Status DEFAULT N'Pending'
                    CONSTRAINT CK_MemberApps_Status CHECK (Status IN (N'Pending', N'Info requested', N'Approved', N'Rejected')),
    InfoRequest     NVARCHAR(600) NULL,
    ApplicantReply  NVARCHAR(1000) NULL,
    DecisionReason  NVARCHAR(600) NULL,
    SubmittedUtc    DATETIME2 NOT NULL CONSTRAINT DF_MemberApps_Submitted DEFAULT SYSUTCDATETIME(),
    DecidedUtc      DATETIME2 NULL,
    DecidedBy       INT NULL CONSTRAINT FK_MemberApps_Staff REFERENCES dbo.StaffAccounts(StaffId)
);
CREATE TABLE dbo.MemberProfiles (
    UserId           INT NOT NULL CONSTRAINT PK_MemberProfiles PRIMARY KEY CONSTRAINT FK_MemberProfiles_User REFERENCES dbo.Users(UserId),
    DisplayName      NVARCHAR(60)  NOT NULL,
    Bio              NVARCHAR(600) NULL,
    PublicArea       NVARCHAR(80)  NOT NULL,
    Emirate          NVARCHAR(40)  NOT NULL,
    Status           NVARCHAR(20)  NOT NULL CONSTRAINT DF_MemberProfiles_Status DEFAULT N'Approved' CONSTRAINT CK_MemberProfiles_Status CHECK (Status IN (N'Approved', N'Suspended')),
    Tier             NVARCHAR(30)  NOT NULL CONSTRAINT DF_MemberProfiles_Tier DEFAULT N'Standard',
    Rating           DECIMAL(3,2)  NOT NULL CONSTRAINT DF_MemberProfiles_Rating DEFAULT 0,
    RatingCount      INT NOT NULL CONSTRAINT DF_MemberProfiles_RC DEFAULT 0,
    CompletedRentals INT NOT NULL CONSTRAINT DF_MemberProfiles_CR DEFAULT 0,
    ApprovedUtc      DATETIME2 NOT NULL CONSTRAINT DF_MemberProfiles_Approved DEFAULT SYSUTCDATETIME(),
    UpdatedUtc       DATETIME2 NULL
);
CREATE TABLE dbo.MemberLocations (
    MemberLocationId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MemberLocations PRIMARY KEY,
    UserId           INT NOT NULL CONSTRAINT FK_MemberLocations_User REFERENCES dbo.Users(UserId),
    Name             NVARCHAR(60)  NOT NULL,
    Address          NVARCHAR(300) NOT NULL,
    PublicArea       NVARCHAR(80)  NOT NULL,
    Emirate          NVARCHAR(40)  NOT NULL,
    Latitude         DECIMAL(9,6) NULL,
    Longitude        DECIMAL(9,6) NULL,
    Instructions     NVARCHAR(600) NULL,
    IsDefault        BIT NOT NULL CONSTRAINT DF_MemberLocations_Default DEFAULT 0,
    IsDeleted        BIT NOT NULL CONSTRAINT DF_MemberLocations_Deleted DEFAULT 0
);
CREATE TABLE dbo.MemberPayoutAccounts (
    AccountId       INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MemberPayoutAccounts PRIMARY KEY,
    UserId          INT NOT NULL CONSTRAINT FK_PayoutAccounts_User REFERENCES dbo.Users(UserId),
    BankName        NVARCHAR(60)  NOT NULL,
    AccountHolder   NVARCHAR(120) NOT NULL,
    IbanEncrypted   NVARCHAR(500) NOT NULL,
    IbanLast4       NVARCHAR(4)   NOT NULL,
    BankCode        NVARCHAR(20)  NULL,          -- routing / IFSC / sort code where the country doesn't use IBANs
    IsDefault       BIT NOT NULL CONSTRAINT DF_PayoutAccounts_Default DEFAULT 1,
    ActiveFromUtc   DATETIME2 NOT NULL CONSTRAINT DF_PayoutAccounts_Active DEFAULT SYSUTCDATETIME(),
    CreatedUtc      DATETIME2 NOT NULL CONSTRAINT DF_PayoutAccounts_Created DEFAULT SYSUTCDATETIME(),
    IsDeleted       BIT NOT NULL CONSTRAINT DF_PayoutAccounts_Deleted DEFAULT 0
);
CREATE TABLE dbo.MemberStatusHistory (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MemberStatusHistory PRIMARY KEY,
    UserId      INT NOT NULL CONSTRAINT FK_MemberStatusHistory_User REFERENCES dbo.Users(UserId),
    OldStatus   NVARCHAR(30) NULL,
    NewStatus   NVARCHAR(30) NOT NULL,
    Reason      NVARCHAR(600) NULL,
    ByStaffId   INT NULL CONSTRAINT FK_MemberStatusHistory_Staff REFERENCES dbo.StaffAccounts(StaffId),
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_MemberStatusHistory_Created DEFAULT SYSUTCDATETIME()
);
GO

/* ---------- Catalogue ---------- */
-- Admin-managed list of emirates/served areas (QA F-10). The single source for every emirate dropdown
-- and filter; the pipe-joined active names are mirrored into the SystemSettings key 'locations.emirates'
-- so existing reads keep working. Records still store the emirate name string.
CREATE TABLE dbo.Emirates (
    EmirateId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Emirates PRIMARY KEY,
    NameEn      NVARCHAR(80)  NOT NULL CONSTRAINT UQ_Emirates_NameEn UNIQUE,
    NameAr      NVARCHAR(80)  NULL,
    SortOrder   INT NOT NULL CONSTRAINT DF_Emirates_Sort DEFAULT 0,
    IsActive    BIT NOT NULL CONSTRAINT DF_Emirates_Active DEFAULT 1
);
GO

-- Display currencies (F-07). All money is stored and settled in the base currency (AED);
-- these drive the shopfront price display only, using admin-entered manual rates.
CREATE TABLE dbo.Currencies (
    Code          CHAR(3)       NOT NULL CONSTRAINT PK_Currencies PRIMARY KEY,
    NameEn        NVARCHAR(60)  NOT NULL,
    NameAr        NVARCHAR(60)  NULL,
    Symbol        NVARCHAR(8)   NOT NULL,
    DecimalPlaces TINYINT       NOT NULL CONSTRAINT DF_Currencies_Dp DEFAULT 2,
    RateToBase    DECIMAL(18,6) NOT NULL,   -- 1 unit of this currency = RateToBase AED
    IsBase        BIT           NOT NULL CONSTRAINT DF_Currencies_Base DEFAULT 0,
    IsActive      BIT           NOT NULL CONSTRAINT DF_Currencies_Active DEFAULT 1,
    SortOrder     INT           NOT NULL CONSTRAINT DF_Currencies_Sort DEFAULT 0,
    UpdatedUtc    DATETIME2     NULL,
    CONSTRAINT CK_Currencies_Rate CHECK (RateToBase > 0)
);
GO

-- Per-country tax rates (F-07), admin-editable. The marketplace's operating country
-- (pricing.operatingCountry) selects the VAT rate applied at checkout.
CREATE TABLE dbo.TaxRates (
    Country     NVARCHAR(60)  NOT NULL CONSTRAINT PK_TaxRates PRIMARY KEY,
    NameAr      NVARCHAR(60)  NULL,
    RatePercent DECIMAL(5,2)  NOT NULL CONSTRAINT DF_TaxRates_Rate DEFAULT 0,
    CurrencyCode CHAR(3)      NOT NULL CONSTRAINT DF_TaxRates_Currency DEFAULT 'AED', -- currency customers from this country see and pay in
    IsActive    BIT           NOT NULL CONSTRAINT DF_TaxRates_Active DEFAULT 1,
    SortOrder   INT           NOT NULL CONSTRAINT DF_TaxRates_Sort DEFAULT 0,
    CONSTRAINT CK_TaxRates_Rate CHECK (RatePercent >= 0 AND RatePercent <= 100)
);
GO

CREATE TABLE dbo.Categories (
    CategoryId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Categories PRIMARY KEY,
    Slug           NVARCHAR(60)  NOT NULL CONSTRAINT UQ_Categories_Slug UNIQUE,
    Name           NVARCHAR(80)  NOT NULL,
    Description    NVARCHAR(400) NULL,
    NameAr         NVARCHAR(80)  NULL,
    DescriptionAr  NVARCHAR(400) NULL,
    Icon           NVARCHAR(40)  NOT NULL CONSTRAINT DF_Categories_Icon DEFAULT N'box-seam',
    ImagePath      NVARCHAR(200) NULL,
    ImageFileId    UNIQUEIDENTIFIER NULL CONSTRAINT FK_Categories_File REFERENCES dbo.StoredFiles(FileId),
    SortOrder      INT NOT NULL CONSTRAINT DF_Categories_Sort DEFAULT 0,
    IsFeatured     BIT NOT NULL CONSTRAINT DF_Categories_Featured DEFAULT 0,
    Status         NVARCHAR(20) NOT NULL CONSTRAINT DF_Categories_Status DEFAULT N'Active' CONSTRAINT CK_Categories_Status CHECK (Status IN (N'Active', N'Hidden')),
    ApprovalRule   NVARCHAR(30) NOT NULL CONSTRAINT DF_Categories_Approval DEFAULT N'Global',
    MinDeposit     DECIMAL(18,2) NULL,
    MetaTitle      NVARCHAR(120) NULL,
    MetaDescription NVARCHAR(300) NULL,
    CreatedUtc     DATETIME2 NOT NULL CONSTRAINT DF_Categories_Created DEFAULT SYSUTCDATETIME(),
    IsDeleted      BIT NOT NULL CONSTRAINT DF_Categories_Deleted DEFAULT 0
);
CREATE TABLE dbo.Subcategories (
    SubcategoryId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Subcategories PRIMARY KEY,
    CategoryId    INT NOT NULL CONSTRAINT FK_Subcategories_Category REFERENCES dbo.Categories(CategoryId),
    Slug          NVARCHAR(60) NOT NULL,
    Name          NVARCHAR(80) NOT NULL,
    Description   NVARCHAR(400) NULL,
    NameAr        NVARCHAR(80)  NULL,
    SortOrder     INT NOT NULL CONSTRAINT DF_Subcategories_Sort DEFAULT 0,
    Status        NVARCHAR(20) NOT NULL CONSTRAINT DF_Subcategories_Status DEFAULT N'Active' CONSTRAINT CK_Subcategories_Status CHECK (Status IN (N'Active', N'Hidden')),
    IsDeleted     BIT NOT NULL CONSTRAINT DF_Subcategories_Deleted DEFAULT 0,
    CONSTRAINT UQ_Subcategories_Slug UNIQUE (CategoryId, Slug)
);
CREATE TABLE dbo.CategoryFields (
    FieldId      INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CategoryFields PRIMARY KEY,
    CategoryId   INT NOT NULL CONSTRAINT FK_CategoryFields_Category REFERENCES dbo.Categories(CategoryId),
    Label        NVARCHAR(80) NOT NULL,
    FieldType    NVARCHAR(20) NOT NULL CONSTRAINT CK_CategoryFields_Type CHECK (FieldType IN (N'Text', N'Number', N'Select', N'Yes/No')),
    Options      NVARCHAR(600) NULL,
    IsRequired   BIT NOT NULL CONSTRAINT DF_CategoryFields_Req DEFAULT 0,
    IsFilterable BIT NOT NULL CONSTRAINT DF_CategoryFields_Filter DEFAULT 0,
    SortOrder    INT NOT NULL CONSTRAINT DF_CategoryFields_Sort DEFAULT 0
);
CREATE TABLE dbo.Listings (
    ListingId          INT IDENTITY(1000,1) NOT NULL CONSTRAINT PK_Listings PRIMARY KEY,
    PublicRef          AS (N'RN-' + CAST(ListingId AS NVARCHAR(10))) PERSISTED,
    OwnerType          CHAR(1) NOT NULL CONSTRAINT CK_Listings_OwnerType CHECK (OwnerType IN ('M', 'R')),
    OwnerUserId        INT NULL CONSTRAINT FK_Listings_Owner REFERENCES dbo.Users(UserId),
    RentlyLocationId   INT NULL CONSTRAINT FK_Listings_RentlyLocation REFERENCES dbo.RentlyLocations(LocationId),
    MemberLocationId   INT NULL CONSTRAINT FK_Listings_MemberLocation REFERENCES dbo.MemberLocations(MemberLocationId),
    ReturnRentlyLocationId INT NULL CONSTRAINT FK_Listings_ReturnLocation REFERENCES dbo.RentlyLocations(LocationId),
    CategoryId         INT NOT NULL CONSTRAINT FK_Listings_Category REFERENCES dbo.Categories(CategoryId),
    SubcategoryId      INT NULL CONSTRAINT FK_Listings_Subcategory REFERENCES dbo.Subcategories(SubcategoryId),
    Name               NVARCHAR(80)  NOT NULL,
    Brand              NVARCHAR(60)  NULL,
    Model              NVARCHAR(60)  NULL,
    Description        NVARCHAR(4000) NOT NULL,
    Condition          NVARCHAR(20)  NOT NULL CONSTRAINT CK_Listings_Condition CHECK (Condition IN (N'Like new', N'Excellent', N'Very good', N'Good', N'Fair')),
    HourlyPrice        DECIMAL(18,2) NULL CONSTRAINT CK_Listings_Hourly CHECK (HourlyPrice IS NULL OR HourlyPrice > 0),
    DailyPrice         DECIMAL(18,2) NOT NULL CONSTRAINT CK_Listings_Daily CHECK (DailyPrice > 0),
    WeeklyPrice        DECIMAL(18,2) NULL CONSTRAINT CK_Listings_Weekly CHECK (WeeklyPrice IS NULL OR WeeklyPrice > 0),
    MonthlyPrice       DECIMAL(18,2) NULL CONSTRAINT CK_Listings_Monthly CHECK (MonthlyPrice IS NULL OR MonthlyPrice > 0),
    Discount3Days      DECIMAL(5,2) NULL,
    Discount7Days      DECIMAL(5,2) NULL,
    Discount28Days     DECIMAL(5,2) NULL,
    Deposit            DECIMAL(18,2) NOT NULL CONSTRAINT CK_Listings_Deposit CHECK (Deposit >= 0),
    ReplacementValue   DECIMAL(18,2) NULL,
    MinDays            INT NOT NULL CONSTRAINT DF_Listings_MinDays DEFAULT 1,
    MaxDays            INT NOT NULL CONSTRAINT DF_Listings_MaxDays DEFAULT 30,
    MinNoticeHours     INT NOT NULL CONSTRAINT DF_Listings_Notice DEFAULT 12,
    BufferHours        INT NOT NULL CONSTRAINT DF_Listings_Buffer DEFAULT 0,
    PickupFrom         TIME(0) NOT NULL CONSTRAINT DF_Listings_PickupFrom DEFAULT '09:00',
    PickupTo           TIME(0) NOT NULL CONSTRAINT DF_Listings_PickupTo DEFAULT '21:00',
    ReturnFrom         TIME(0) NOT NULL CONSTRAINT DF_Listings_ReturnFrom DEFAULT '09:00',
    ReturnTo           TIME(0) NOT NULL CONSTRAINT DF_Listings_ReturnTo DEFAULT '20:00',
    AppointmentRequired BIT NOT NULL CONSTRAINT DF_Listings_Appt DEFAULT 1,
    PublicArea         NVARCHAR(80) NOT NULL,
    Emirate            NVARCHAR(40) NOT NULL,
    PickupInstructions NVARCHAR(1000) NULL,
    ReturnInstructions NVARCHAR(1000) NULL,
    RentalTerms        NVARCHAR(2000) NULL,
    CancellationPolicy NVARCHAR(30) NOT NULL CONSTRAINT DF_Listings_Cancel DEFAULT N'Moderate',
    DamageTerms        NVARCHAR(1000) NULL,
    LateTerms          NVARCHAR(1000) NULL,
    ExtraInstructions  NVARCHAR(1000) NULL,
    GraceMinutes       INT NOT NULL CONSTRAINT DF_Listings_Grace DEFAULT 60,
    LateFeeHourly      DECIMAL(18,2) NULL,
    LateFeeDailyMax    DECIMAL(18,2) NULL,
    InstantBooking     BIT NOT NULL CONSTRAINT DF_Listings_Instant DEFAULT 1,
    Status             NVARCHAR(30) NOT NULL CONSTRAINT DF_Listings_Status DEFAULT N'Draft'
                       CONSTRAINT CK_Listings_Status CHECK (Status IN (N'Draft', N'Pending Approval', N'Published', N'Rejected', N'Temporarily Unavailable', N'Suspended', N'Archived', N'Hidden', N'Unavailable', N'Maintenance', N'Damaged')),
    StatusReason       NVARCHAR(600) NULL,
    IsReported         BIT NOT NULL CONSTRAINT DF_Listings_Reported DEFAULT 0,
    Rating             DECIMAL(3,2) NOT NULL CONSTRAINT DF_Listings_Rating DEFAULT 0,
    ReviewCount        INT NOT NULL CONSTRAINT DF_Listings_ReviewCount DEFAULT 0,
    BookingCount       INT NOT NULL CONSTRAINT DF_Listings_BookingCount DEFAULT 0,
    ViewCount          INT NOT NULL CONSTRAINT DF_Listings_ViewCount DEFAULT 0,
    AssetTag           NVARCHAR(40) NULL,
    PurchasePrice      DECIMAL(18,2) NULL,
    PurchaseDate       DATE NULL,
    CreatedUtc         DATETIME2 NOT NULL CONSTRAINT DF_Listings_Created DEFAULT SYSUTCDATETIME(),
    UpdatedUtc         DATETIME2 NULL,
    PublishedUtc       DATETIME2 NULL,
    IsDeleted          BIT NOT NULL CONSTRAINT DF_Listings_Deleted DEFAULT 0,
    RowVer             ROWVERSION,
    CONSTRAINT CK_Listings_Owner CHECK ((OwnerType = 'M' AND OwnerUserId IS NOT NULL) OR (OwnerType = 'R' AND OwnerUserId IS NULL AND RentlyLocationId IS NOT NULL)),
    CONSTRAINT CK_Listings_Days CHECK (MinDays >= 1 AND MaxDays >= MinDays)
);
CREATE TABLE dbo.ListingImages (
    ImageId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ListingImages PRIMARY KEY,
    ListingId   INT NOT NULL CONSTRAINT FK_ListingImages_Listing REFERENCES dbo.Listings(ListingId),
    FileId      UNIQUEIDENTIFIER NULL CONSTRAINT FK_ListingImages_File REFERENCES dbo.StoredFiles(FileId),
    StaticPath  NVARCHAR(200) NULL,
    SortOrder   INT NOT NULL,
    CONSTRAINT CK_ListingImages_Source CHECK (FileId IS NOT NULL OR StaticPath IS NOT NULL)
);
CREATE TABLE dbo.ListingSpecifications (
    SpecId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ListingSpecifications PRIMARY KEY,
    ListingId  INT NOT NULL CONSTRAINT FK_ListingSpecs_Listing REFERENCES dbo.Listings(ListingId),
    Name       NVARCHAR(60)  NOT NULL,
    Value      NVARCHAR(200) NOT NULL,
    SortOrder  INT NOT NULL
);
CREATE TABLE dbo.ListingAdditionalCharges (
    ChargeId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ListingCharges PRIMARY KEY,
    ListingId  INT NOT NULL CONSTRAINT FK_ListingCharges_Listing REFERENCES dbo.Listings(ListingId),
    Name       NVARCHAR(60) NOT NULL,
    Amount     DECIMAL(18,2) NOT NULL CONSTRAINT CK_ListingCharges_Amount CHECK (Amount >= 0),
    Basis      NVARCHAR(20) NOT NULL CONSTRAINT CK_ListingCharges_Basis CHECK (Basis IN (N'Per booking', N'Per day'))
);
/* Availability: confirmed bookings, checkout reservations, owner blocks and maintenance — one table, so overlap checks are a single query. */
CREATE TABLE dbo.AvailabilityBlocks (
    BlockId     BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AvailabilityBlocks PRIMARY KEY,
    ListingId   INT NOT NULL CONSTRAINT FK_Blocks_Listing REFERENCES dbo.Listings(ListingId),
    StartUtc    DATETIME2 NOT NULL,
    EndUtc      DATETIME2 NOT NULL,
    BlockType   NVARCHAR(20) NOT NULL CONSTRAINT CK_Blocks_Type CHECK (BlockType IN (N'Booking', N'Reservation', N'Blocked', N'Maintenance')),
    BookingId   INT NULL,
    ExpiresUtc  DATETIME2 NULL,
    Reason      NVARCHAR(200) NULL,
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_Blocks_Created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_Blocks_Range CHECK (EndUtc > StartUtc)
);
CREATE TABLE dbo.ListingStatusHistory (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ListingStatusHistory PRIMARY KEY,
    ListingId   INT NOT NULL CONSTRAINT FK_ListingStatusHistory_Listing REFERENCES dbo.Listings(ListingId),
    OldStatus   NVARCHAR(30) NULL,
    NewStatus   NVARCHAR(30) NOT NULL,
    Reason      NVARCHAR(600) NULL,
    ActorType   NVARCHAR(10) NOT NULL,
    ActorId     INT NULL,
    ActorName   NVARCHAR(120) NULL,
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_ListingStatusHistory_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.ListingReports (
    ReportId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ListingReports PRIMARY KEY,
    ListingId    INT NOT NULL CONSTRAINT FK_ListingReports_Listing REFERENCES dbo.Listings(ListingId),
    ReporterUserId INT NULL CONSTRAINT FK_ListingReports_User REFERENCES dbo.Users(UserId),
    Reason       NVARCHAR(100) NOT NULL,
    Details      NVARCHAR(1000) NOT NULL,
    Status       NVARCHAR(20) NOT NULL CONSTRAINT DF_ListingReports_Status DEFAULT N'Open' CONSTRAINT CK_ListingReports_Status CHECK (Status IN (N'Open', N'Under Review', N'Resolved')),
    Resolution   NVARCHAR(600) NULL,
    ResolvedBy   INT NULL CONSTRAINT FK_ListingReports_Staff REFERENCES dbo.StaffAccounts(StaffId),
    CreatedUtc   DATETIME2 NOT NULL CONSTRAINT DF_ListingReports_Created DEFAULT SYSUTCDATETIME(),
    ResolvedUtc  DATETIME2 NULL
);
CREATE TABLE dbo.Favourites (
    UserId     INT NOT NULL CONSTRAINT FK_Favourites_User REFERENCES dbo.Users(UserId),
    ListingId  INT NOT NULL CONSTRAINT FK_Favourites_Listing REFERENCES dbo.Listings(ListingId),
    CreatedUtc DATETIME2 NOT NULL CONSTRAINT DF_Favourites_Created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Favourites PRIMARY KEY (UserId, ListingId)
);
CREATE TABLE dbo.ItemRequests (
    RequestId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ItemRequests PRIMARY KEY,
    UserId     INT NULL CONSTRAINT FK_ItemRequests_User REFERENCES dbo.Users(UserId),
    SearchText NVARCHAR(100) NOT NULL,
    CreatedUtc DATETIME2 NOT NULL CONSTRAINT DF_ItemRequests_Created DEFAULT SYSUTCDATETIME()
);
/* Rently inventory operations */
CREATE TABLE dbo.InventoryAssignments (
    AssignmentId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_InventoryAssignments PRIMARY KEY,
    ListingId    INT NOT NULL CONSTRAINT FK_InvAssign_Listing REFERENCES dbo.Listings(ListingId),
    LocationId   INT NOT NULL CONSTRAINT FK_InvAssign_Location REFERENCES dbo.RentlyLocations(LocationId),
    AssignedUtc  DATETIME2 NOT NULL CONSTRAINT DF_InvAssign_Assigned DEFAULT SYSUTCDATETIME(),
    EndedUtc     DATETIME2 NULL,
    ByStaffId    INT NULL CONSTRAINT FK_InvAssign_Staff REFERENCES dbo.StaffAccounts(StaffId)
);
CREATE TABLE dbo.InventoryMaintenance (
    MaintenanceId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_InventoryMaintenance PRIMARY KEY,
    ListingId     INT NOT NULL CONSTRAINT FK_InvMaint_Listing REFERENCES dbo.Listings(ListingId),
    Issue         NVARCHAR(600) NOT NULL,
    StartDate     DATE NOT NULL,
    ExpectedEnd   DATE NULL,
    CompletedUtc  DATETIME2 NULL,
    Cost          DECIMAL(18,2) NOT NULL CONSTRAINT DF_InvMaint_Cost DEFAULT 0 CONSTRAINT CK_InvMaint_Cost CHECK (Cost >= 0),
    Vendor        NVARCHAR(120) NULL,
    Status        NVARCHAR(20) NOT NULL CONSTRAINT DF_InvMaint_Status DEFAULT N'In review' CONSTRAINT CK_InvMaint_Status CHECK (Status IN (N'In review', N'Completed')),
    ByStaffId     INT NULL CONSTRAINT FK_InvMaint_Staff REFERENCES dbo.StaffAccounts(StaffId),
    CreatedUtc    DATETIME2 NOT NULL CONSTRAINT DF_InvMaint_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.InventoryConditionHistory (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_InventoryConditionHistory PRIMARY KEY,
    ListingId   INT NOT NULL CONSTRAINT FK_InvCond_Listing REFERENCES dbo.Listings(ListingId),
    Condition   NVARCHAR(40) NOT NULL,
    Note        NVARCHAR(600) NULL,
    BookingId   INT NULL,
    ByStaffId   INT NULL CONSTRAINT FK_InvCond_Staff REFERENCES dbo.StaffAccounts(StaffId),
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_InvCond_Created DEFAULT SYSUTCDATETIME()
);
GO

/* ---------- Bookings ---------- */
CREATE TABLE dbo.Bookings (
    BookingId            INT IDENTITY(260000,1) NOT NULL CONSTRAINT PK_Bookings PRIMARY KEY,
    BookingRef           AS (N'BK-' + CAST(BookingId AS NVARCHAR(10))) PERSISTED,
    ListingId            INT NOT NULL CONSTRAINT FK_Bookings_Listing REFERENCES dbo.Listings(ListingId),
    RenterUserId         INT NOT NULL CONSTRAINT FK_Bookings_Renter REFERENCES dbo.Users(UserId),
    OwnerType            CHAR(1) NOT NULL CONSTRAINT CK_Bookings_OwnerType CHECK (OwnerType IN ('M', 'R')),
    OwnerUserId          INT NULL CONSTRAINT FK_Bookings_Owner REFERENCES dbo.Users(UserId),
    RentlyLocationId     INT NULL CONSTRAINT FK_Bookings_Location REFERENCES dbo.RentlyLocations(LocationId),
    StartUtc             DATETIME2 NOT NULL,
    EndUtc               DATETIME2 NOT NULL,
    Days                 INT NOT NULL CONSTRAINT CK_Bookings_Days CHECK (Days >= 1),
    PriceBasis           NVARCHAR(60) NOT NULL,
    RentalAmount         DECIMAL(18,2) NOT NULL CONSTRAINT CK_Bookings_Rental CHECK (RentalAmount >= 0),
    DiscountAmount       DECIMAL(18,2) NOT NULL CONSTRAINT DF_Bookings_Discount DEFAULT 0,
    AdditionalFees       DECIMAL(18,2) NOT NULL CONSTRAINT DF_Bookings_AddFees DEFAULT 0,
    ServiceFee           DECIMAL(18,2) NOT NULL,
    VatRate              DECIMAL(5,2)  NOT NULL,
    VatAmount            DECIMAL(18,2) NOT NULL,
    TotalAmount          DECIMAL(18,2) NOT NULL,
    DepositAmount        DECIMAL(18,2) NOT NULL,
    CommissionRate       DECIMAL(5,2)  NOT NULL,
    CommissionBase       DECIMAL(18,2) NOT NULL,
    CommissionAmount     DECIMAL(18,2) NOT NULL,
    MemberEarningAmount  DECIMAL(18,2) NOT NULL,
    Currency             CHAR(3) NOT NULL CONSTRAINT DF_Bookings_Currency DEFAULT 'AED',
    PromotionCode        NVARCHAR(30) NULL,
    Status               NVARCHAR(30) NOT NULL CONSTRAINT CK_Bookings_Status CHECK (Status IN (
                           N'Pending Payment', N'Pending Owner Approval', N'Confirmed', N'Ready for Pickup', N'Collected', N'Active Rental',
                           N'Extension Requested', N'Return Due', N'Overdue', N'Returned', N'Completed', N'Cancellation Requested', N'Cancelled',
                           N'Refund Pending', N'Refunded', N'Disputed', N'Rejected', N'Expired')),
    PaymentStatus        NVARCHAR(30) NOT NULL CONSTRAINT DF_Bookings_PayStatus DEFAULT N'Pending',
    IdempotencyKey       NVARCHAR(64) NOT NULL,
    ReservationExpiresUtc DATETIME2 NULL,
    PickupSlot           NVARCHAR(20) NULL,
    PickupLocationText   NVARCHAR(400) NOT NULL,
    PickupPublicArea     NVARCHAR(120) NOT NULL,
    PickupInstructions   NVARCHAR(1000) NULL,
    ReturnLocationText   NVARCHAR(400) NOT NULL,
    ReturnInstructions   NVARCHAR(1000) NULL,
    GraceMinutes         INT NOT NULL,
    LateFeeHourly        DECIMAL(18,2) NOT NULL,
    LateFeeDailyMax      DECIMAL(18,2) NOT NULL,
    LateFeeAmount        DECIMAL(18,2) NOT NULL CONSTRAINT DF_Bookings_LateFee DEFAULT 0,
    CancellationPolicy   NVARCHAR(30) NOT NULL,
    TermsAcceptedUtc     DATETIME2 NULL,
    ConfirmedUtc         DATETIME2 NULL,
    ReadyUtc             DATETIME2 NULL,
    CollectedUtc         DATETIME2 NULL,
    ReturnedUtc          DATETIME2 NULL,
    CompletedUtc         DATETIME2 NULL,
    CancelledUtc         DATETIME2 NULL,
    CancelReason         NVARCHAR(600) NULL,
    RescheduleCount      INT NOT NULL CONSTRAINT DF_Bookings_RescheduleCount DEFAULT 0,
    RescheduledUtc       DATETIME2 NULL,
    ChargeCurrency       CHAR(3) NULL,          -- currency the customer pays in (their market); ledger amounts stay in Currency
    ChargeFxRate         DECIMAL(18,6) NULL,    -- base-currency units per 1 ChargeCurrency, frozen at booking time
    TaxCountry           NVARCHAR(60) NULL,     -- market whose tax rate was applied
    OwnerResponseDueUtc  DATETIME2 NULL,
    CreatedUtc           DATETIME2 NOT NULL CONSTRAINT DF_Bookings_Created DEFAULT SYSUTCDATETIME(),
    UpdatedUtc           DATETIME2 NULL,
    RowVer               ROWVERSION,
    CONSTRAINT UQ_Bookings_Idempotency UNIQUE (RenterUserId, IdempotencyKey),
    CONSTRAINT CK_Bookings_Range CHECK (EndUtc > StartUtc),
    CONSTRAINT CK_Bookings_Money CHECK (TotalAmount = RentalAmount - DiscountAmount + AdditionalFees + ServiceFee + VatAmount)
);
ALTER TABLE dbo.AvailabilityBlocks ADD CONSTRAINT FK_Blocks_Booking FOREIGN KEY (BookingId) REFERENCES dbo.Bookings(BookingId);
ALTER TABLE dbo.InventoryConditionHistory ADD CONSTRAINT FK_InvCond_Booking FOREIGN KEY (BookingId) REFERENCES dbo.Bookings(BookingId);
CREATE TABLE dbo.BookingStatusHistory (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_BookingStatusHistory PRIMARY KEY,
    BookingId   INT NOT NULL CONSTRAINT FK_BookingStatusHistory_Booking REFERENCES dbo.Bookings(BookingId),
    FromStatus  NVARCHAR(30) NULL,
    ToStatus    NVARCHAR(30) NOT NULL,
    ActorType   NVARCHAR(10) NOT NULL,
    ActorId     INT NULL,
    ActorName   NVARCHAR(120) NULL,
    Reason      NVARCHAR(600) NULL,
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_BookingStatusHistory_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.BookingTermsSnapshots (
    BookingId  INT NOT NULL CONSTRAINT PK_BookingTermsSnapshots PRIMARY KEY CONSTRAINT FK_TermsSnapshot_Booking REFERENCES dbo.Bookings(BookingId),
    TermsJson  NVARCHAR(MAX) NOT NULL,
    PriceJson  NVARCHAR(MAX) NOT NULL,
    CreatedUtc DATETIME2 NOT NULL CONSTRAINT DF_TermsSnapshot_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.BookingExtensions (
    ExtensionId      INT IDENTITY(300,1) NOT NULL CONSTRAINT PK_BookingExtensions PRIMARY KEY,
    BookingId        INT NOT NULL CONSTRAINT FK_Extensions_Booking REFERENCES dbo.Bookings(BookingId),
    OldEndUtc        DATETIME2 NOT NULL,
    RequestedEndUtc  DATETIME2 NOT NULL,
    ExtraDays        INT NOT NULL,
    ExtraAmount      DECIMAL(18,2) NOT NULL,
    VatAmount        DECIMAL(18,2) NOT NULL,
    CommissionAmount DECIMAL(18,2) NOT NULL,
    Status           NVARCHAR(20) NOT NULL CONSTRAINT DF_Extensions_Status DEFAULT N'Pending' CONSTRAINT CK_Extensions_Status CHECK (Status IN (N'Pending', N'Approved', N'Rejected', N'Paid', N'Cancelled')),
    Message          NVARCHAR(600) NULL,
    DecisionReason   NVARCHAR(600) NULL,
    RequestedUtc     DATETIME2 NOT NULL CONSTRAINT DF_Extensions_Requested DEFAULT SYSUTCDATETIME(),
    DecidedUtc       DATETIME2 NULL,
    DecidedByType    NVARCHAR(10) NULL,
    DecidedById      INT NULL,
    CONSTRAINT CK_Extensions_Range CHECK (RequestedEndUtc > OldEndUtc)
);
/* Pickup and return confirmations from each party (renter, owner, staff), with timestamps. */
CREATE TABLE dbo.BookingHandoverRecords (
    RecordId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_BookingHandoverRecords PRIMARY KEY,
    BookingId    INT NOT NULL CONSTRAINT FK_Handover_Booking REFERENCES dbo.Bookings(BookingId),
    Stage        NVARCHAR(10) NOT NULL CONSTRAINT CK_Handover_Stage CHECK (Stage IN (N'Pickup', N'Return')),
    Party        NVARCHAR(10) NOT NULL CONSTRAINT CK_Handover_Party CHECK (Party IN (N'Renter', N'Owner', N'Staff')),
    ActorId      INT NULL,
    ActorName    NVARCHAR(120) NULL,
    ConfirmedUtc DATETIME2 NOT NULL CONSTRAINT DF_Handover_Confirmed DEFAULT SYSUTCDATETIME(),
    Condition    NVARCHAR(60) NULL,
    IdCheck      NVARCHAR(60) NULL,
    Accessories  NVARCHAR(600) NULL,
    Notes        NVARCHAR(1000) NULL,
    CONSTRAINT UQ_Handover UNIQUE (BookingId, Stage, Party)
);
CREATE TABLE dbo.BookingConditionReports (
    ReportId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_BookingConditionReports PRIMARY KEY,
    BookingId    INT NOT NULL CONSTRAINT FK_ConditionReports_Booking REFERENCES dbo.Bookings(BookingId),
    Stage        NVARCHAR(20) NOT NULL CONSTRAINT CK_ConditionReports_Stage CHECK (Stage IN (N'Pickup', N'Return', N'Inspection', N'Damage', N'Missing')),
    Condition    NVARCHAR(60) NOT NULL,
    Notes        NVARCHAR(2000) NULL,
    EstimatedCost DECIMAL(18,2) NULL,
    ByType       NVARCHAR(10) NOT NULL,
    ById         INT NULL,
    Status       NVARCHAR(20) NOT NULL CONSTRAINT DF_ConditionReports_Status DEFAULT N'Open',
    CreatedUtc   DATETIME2 NOT NULL CONSTRAINT DF_ConditionReports_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.ConditionReportPhotos (
    ReportId INT NOT NULL CONSTRAINT FK_ReportPhotos_Report REFERENCES dbo.BookingConditionReports(ReportId),
    FileId   UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ReportPhotos_File REFERENCES dbo.StoredFiles(FileId),
    CONSTRAINT PK_ConditionReportPhotos PRIMARY KEY (ReportId, FileId)
);
CREATE TABLE dbo.BookingCancellationRequests (
    RequestId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_BookingCancellationRequests PRIMARY KEY,
    BookingId     INT NOT NULL CONSTRAINT FK_CancelReq_Booking REFERENCES dbo.Bookings(BookingId),
    RequestedByType NVARCHAR(10) NOT NULL,
    RequestedById INT NULL,
    Reason        NVARCHAR(100) NOT NULL,
    Note          NVARCHAR(1000) NULL,
    RefundAmount  DECIMAL(18,2) NOT NULL,
    Status        NVARCHAR(20) NOT NULL CONSTRAINT DF_CancelReq_Status DEFAULT N'Requested' CONSTRAINT CK_CancelReq_Status CHECK (Status IN (N'Requested', N'Approved', N'Rejected')),
    CreatedUtc    DATETIME2 NOT NULL CONSTRAINT DF_CancelReq_Created DEFAULT SYSUTCDATETIME(),
    ProcessedUtc  DATETIME2 NULL
);
/* Issues, pickup problems, complaints and support cases. */
CREATE TABLE dbo.SupportCases (
    CaseId        INT IDENTITY(44000,1) NOT NULL CONSTRAINT PK_SupportCases PRIMARY KEY,
    CaseRef       AS (N'CS-' + CAST(CaseId AS NVARCHAR(10))) PERSISTED,
    BookingId     INT NULL CONSTRAINT FK_SupportCases_Booking REFERENCES dbo.Bookings(BookingId),
    FromUserId    INT NULL CONSTRAINT FK_SupportCases_From REFERENCES dbo.Users(UserId),
    AgainstUserId INT NULL CONSTRAINT FK_SupportCases_Against REFERENCES dbo.Users(UserId),
    Kind          NVARCHAR(20) NOT NULL CONSTRAINT CK_SupportCases_Kind CHECK (Kind IN (N'Issue', N'Pickup issue', N'Complaint', N'Contact')),
    IssueType     NVARCHAR(100) NOT NULL,
    Urgency       NVARCHAR(20) NOT NULL CONSTRAINT DF_SupportCases_Urgency DEFAULT N'Normal',
    Description   NVARCHAR(2000) NOT NULL,
    Status        NVARCHAR(20) NOT NULL CONSTRAINT DF_SupportCases_Status DEFAULT N'Open' CONSTRAINT CK_SupportCases_Status CHECK (Status IN (N'Open', N'Under Review', N'Resolved')),
    Resolution    NVARCHAR(1000) NULL,
    ResolvedBy    INT NULL CONSTRAINT FK_SupportCases_Staff REFERENCES dbo.StaffAccounts(StaffId),
    CreatedUtc    DATETIME2 NOT NULL CONSTRAINT DF_SupportCases_Created DEFAULT SYSUTCDATETIME(),
    ResolvedUtc   DATETIME2 NULL
);
CREATE TABLE dbo.SupportCaseFiles (
    CaseId INT NOT NULL CONSTRAINT FK_CaseFiles_Case REFERENCES dbo.SupportCases(CaseId),
    FileId UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_CaseFiles_File REFERENCES dbo.StoredFiles(FileId),
    CONSTRAINT PK_SupportCaseFiles PRIMARY KEY (CaseId, FileId)
);
CREATE TABLE dbo.CaseNotes (
    NoteId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CaseNotes PRIMARY KEY,
    TargetType NVARCHAR(20) NOT NULL,
    TargetId   INT NOT NULL,
    StaffId    INT NOT NULL CONSTRAINT FK_CaseNotes_Staff REFERENCES dbo.StaffAccounts(StaffId),
    Body       NVARCHAR(2000) NOT NULL,
    CreatedUtc DATETIME2 NOT NULL CONSTRAINT DF_CaseNotes_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.ContactMessages (
    MessageId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ContactMessages PRIMARY KEY,
    Name       NVARCHAR(120) NOT NULL,
    Email      NVARCHAR(256) NOT NULL,
    Mobile     NVARCHAR(30) NULL,
    Topic      NVARCHAR(60) NOT NULL,
    BookingRef NVARCHAR(20) NULL,
    Body       NVARCHAR(2000) NOT NULL,
    Status     NVARCHAR(20) NOT NULL CONSTRAINT DF_ContactMessages_Status DEFAULT N'Open',
    CreatedUtc DATETIME2 NOT NULL CONSTRAINT DF_ContactMessages_Created DEFAULT SYSUTCDATETIME()
);
GO

/* ---------- Finance ---------- */
CREATE TABLE dbo.CommissionRates (
    RateId           INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CommissionRates PRIMARY KEY,
    Rate             DECIMAL(5,2) NOT NULL CONSTRAINT CK_CommissionRates_Rate CHECK (Rate >= 0 AND Rate <= 50),
    Scope            NVARCHAR(30) NOT NULL CONSTRAINT DF_CommissionRates_Scope DEFAULT N'All',
    EffectiveFromUtc DATETIME2 NOT NULL,
    EffectiveToUtc   DATETIME2 NULL,
    Note             NVARCHAR(300) NULL,
    CreatedBy        NVARCHAR(120) NOT NULL,
    CreatedUtc       DATETIME2 NOT NULL CONSTRAINT DF_CommissionRates_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.Payments (
    PaymentId          INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Payments PRIMARY KEY,
    PaymentRef         NVARCHAR(40) NOT NULL CONSTRAINT UQ_Payments_Ref UNIQUE,
    BookingId          INT NOT NULL CONSTRAINT FK_Payments_Booking REFERENCES dbo.Bookings(BookingId),
    ExtensionId        INT NULL CONSTRAINT FK_Payments_Extension REFERENCES dbo.BookingExtensions(ExtensionId),
    Purpose            NVARCHAR(20) NOT NULL CONSTRAINT CK_Payments_Purpose CHECK (Purpose IN (N'Booking', N'Extension', N'Late fee', N'Damage')),
    Provider           NVARCHAR(20) NOT NULL,
    Mode               NVARCHAR(10) NOT NULL CONSTRAINT CK_Payments_Mode CHECK (Mode IN (N'Test', N'Live')),
    ProviderSessionId  NVARCHAR(200) NULL,
    ProviderPaymentId  NVARCHAR(200) NULL,
    Amount             DECIMAL(18,2) NOT NULL CONSTRAINT CK_Payments_Amount CHECK (Amount > 0),
    RentPortion        DECIMAL(18,2) NOT NULL,
    DepositPortion     DECIMAL(18,2) NOT NULL,
    Currency           CHAR(3) NOT NULL,
    Method             NVARCHAR(40) NULL,
    CardLast4          NVARCHAR(4) NULL,
    Status             NVARCHAR(20) NOT NULL CONSTRAINT CK_Payments_Status CHECK (Status IN (N'Pending', N'Successful', N'Failed', N'Cancelled', N'Refunded', N'Partially refunded')),
    RefundedAmount     DECIMAL(18,2) NOT NULL CONSTRAINT DF_Payments_Refunded DEFAULT 0,
    ChargeCurrency     CHAR(3) NULL,            -- what the card was actually charged in (customer's market)
    ChargeAmount       DECIMAL(18,2) NULL,      -- amount in ChargeCurrency; Amount stays in the ledger currency
    FailureReason      NVARCHAR(300) NULL,
    SettlementRef      NVARCHAR(60) NULL,
    ReconciledUtc      DATETIME2 NULL,
    CreatedUtc         DATETIME2 NOT NULL CONSTRAINT DF_Payments_Created DEFAULT SYSUTCDATETIME(),
    PaidUtc            DATETIME2 NULL,
    CONSTRAINT CK_Payments_Refund CHECK (RefundedAmount >= 0 AND RefundedAmount <= Amount)
);
CREATE TABLE dbo.PaymentTransactions (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PaymentTransactions PRIMARY KEY,
    PaymentId   INT NOT NULL CONSTRAINT FK_PaymentTx_Payment REFERENCES dbo.Payments(PaymentId),
    Type        NVARCHAR(30) NOT NULL,
    ProviderRef NVARCHAR(200) NULL,
    Amount      DECIMAL(18,2) NOT NULL,
    RawStatus   NVARCHAR(60) NULL,
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_PaymentTx_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.WebhookEvents (
    EventId      NVARCHAR(200) NOT NULL CONSTRAINT PK_WebhookEvents PRIMARY KEY,
    Provider     NVARCHAR(20) NOT NULL,
    Type         NVARCHAR(100) NOT NULL,
    ReceivedUtc  DATETIME2 NOT NULL CONSTRAINT DF_WebhookEvents_Received DEFAULT SYSUTCDATETIME(),
    ProcessedUtc DATETIME2 NULL,
    Outcome      NVARCHAR(200) NULL
);
CREATE TABLE dbo.Refunds (
    RefundId          INT IDENTITY(3300,1) NOT NULL CONSTRAINT PK_Refunds PRIMARY KEY,
    RefundRef         AS (N'RF-' + CAST(RefundId AS NVARCHAR(10))) PERSISTED,
    BookingId         INT NOT NULL CONSTRAINT FK_Refunds_Booking REFERENCES dbo.Bookings(BookingId),
    PaymentId         INT NULL CONSTRAINT FK_Refunds_Payment REFERENCES dbo.Payments(PaymentId),
    Kind              NVARCHAR(10) NOT NULL CONSTRAINT DF_Refunds_Kind DEFAULT N'Rental' CONSTRAINT CK_Refunds_Kind CHECK (Kind IN (N'Rental', N'Deposit', N'Extension')),
    Amount            DECIMAL(18,2) NOT NULL CONSTRAINT CK_Refunds_Amount CHECK (Amount > 0),
    RentPortion       DECIMAL(18,2) NOT NULL,
    VatPortion        DECIMAL(18,2) NOT NULL,
    FeePortion        DECIMAL(18,2) NOT NULL,
    RefundType        NVARCHAR(10) NOT NULL CONSTRAINT CK_Refunds_Type CHECK (RefundType IN (N'Full', N'Partial')),
    Reason            NVARCHAR(600) NOT NULL,
    Status            NVARCHAR(20) NOT NULL CONSTRAINT CK_Refunds_Status CHECK (Status IN (N'Requested', N'Pending', N'Completed', N'Rejected', N'Failed')),
    ProviderRefundId  NVARCHAR(200) NULL,
    IdempotencyKey    NVARCHAR(64) NOT NULL CONSTRAINT UQ_Refunds_Idem UNIQUE,
    RequestedByType   NVARCHAR(10) NOT NULL,
    RequestedById     INT NULL,
    DecidedBy         INT NULL CONSTRAINT FK_Refunds_Staff REFERENCES dbo.StaffAccounts(StaffId),
    DecisionReason    NVARCHAR(600) NULL,
    CreatedUtc        DATETIME2 NOT NULL CONSTRAINT DF_Refunds_Created DEFAULT SYSUTCDATETIME(),
    CompletedUtc      DATETIME2 NULL
);
CREATE TABLE dbo.SecurityDeposits (
    DepositId       INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SecurityDeposits PRIMARY KEY,
    BookingId       INT NOT NULL CONSTRAINT FK_Deposits_Booking REFERENCES dbo.Bookings(BookingId),
    CONSTRAINT UQ_SecurityDeposits_Booking UNIQUE (BookingId),
    Amount          DECIMAL(18,2) NOT NULL CONSTRAINT CK_Deposits_Amount CHECK (Amount >= 0),
    Status          NVARCHAR(20) NOT NULL CONSTRAINT CK_Deposits_Status CHECK (Status IN (N'Pending', N'Held', N'Refundable', N'Disputed', N'Released', N'Partially deducted', N'Deducted', N'Cancelled')),
    HeldUtc         DATETIME2 NULL,
    ReleaseDueUtc   DATETIME2 NULL,
    ReleasedUtc     DATETIME2 NULL,
    ReleasedAmount  DECIMAL(18,2) NOT NULL CONSTRAINT DF_Deposits_Released DEFAULT 0,
    DeductedAmount  DECIMAL(18,2) NOT NULL CONSTRAINT DF_Deposits_Deducted DEFAULT 0,
    PaymentId       INT NULL CONSTRAINT FK_Deposits_Payment REFERENCES dbo.Payments(PaymentId),
    CreatedUtc      DATETIME2 NOT NULL CONSTRAINT DF_Deposits_Created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_Deposits_Balance CHECK (ReleasedAmount + DeductedAmount <= Amount)
);
CREATE TABLE dbo.DepositTransactions (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DepositTransactions PRIMARY KEY,
    DepositId   INT NOT NULL CONSTRAINT FK_DepositTx_Deposit REFERENCES dbo.SecurityDeposits(DepositId),
    Type        NVARCHAR(20) NOT NULL CONSTRAINT CK_DepositTx_Type CHECK (Type IN (N'Hold', N'Release', N'Deduction', N'Cancel')),
    Amount      DECIMAL(18,2) NOT NULL CONSTRAINT CK_DepositTx_Amount CHECK (Amount >= 0),
    Reason      NVARCHAR(600) NULL,
    DisputeId   INT NULL,
    ProviderRef NVARCHAR(200) NULL,
    ActorType   NVARCHAR(10) NOT NULL,
    ActorId     INT NULL,
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_DepositTx_Created DEFAULT SYSUTCDATETIME()
);
/* Immutable commission ledger: adjustments are new rows, never updates. */
CREATE TABLE dbo.CommissionTransactions (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CommissionTransactions PRIMARY KEY,
    BookingId   INT NOT NULL CONSTRAINT FK_CommissionTx_Booking REFERENCES dbo.Bookings(BookingId),
    OwnerType   CHAR(1) NOT NULL,
    Kind        NVARCHAR(20) NOT NULL CONSTRAINT CK_CommissionTx_Kind CHECK (Kind IN (N'Commission', N'Allocation', N'Adjustment')),
    BaseAmount  DECIMAL(18,2) NOT NULL,
    Rate        DECIMAL(5,2) NOT NULL,
    Amount      DECIMAL(18,2) NOT NULL,
    Reason      NVARCHAR(600) NULL,
    ActorType   NVARCHAR(10) NOT NULL,
    ActorId     INT NULL,
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_CommissionTx_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.MemberPayouts (
    PayoutId        INT IDENTITY(1180,1) NOT NULL CONSTRAINT PK_MemberPayouts PRIMARY KEY,
    PayoutRef       AS (N'PO-' + CAST(PayoutId AS NVARCHAR(10))) PERSISTED,
    MemberUserId    INT NOT NULL CONSTRAINT FK_Payouts_Member REFERENCES dbo.Users(UserId),
    AccountId       INT NOT NULL CONSTRAINT FK_Payouts_Account REFERENCES dbo.MemberPayoutAccounts(AccountId),
    Amount          DECIMAL(18,2) NOT NULL CONSTRAINT CK_Payouts_Amount CHECK (Amount > 0),
    Status          NVARCHAR(20) NOT NULL CONSTRAINT CK_Payouts_Status CHECK (Status IN (N'Requested', N'Approved', N'Processing', N'Completed', N'Rejected', N'Failed')),
    Note            NVARCHAR(300) NULL,
    BankReference   NVARCHAR(60) NULL,
    BatchRef        NVARCHAR(40) NULL,
    DecisionReason  NVARCHAR(600) NULL,
    IdempotencyKey  NVARCHAR(64) NOT NULL CONSTRAINT UQ_Payouts_Idem UNIQUE,
    RequestedUtc    DATETIME2 NOT NULL CONSTRAINT DF_Payouts_Requested DEFAULT SYSUTCDATETIME(),
    ApprovedUtc     DATETIME2 NULL,
    ApprovedBy      INT NULL CONSTRAINT FK_Payouts_Approver REFERENCES dbo.StaffAccounts(StaffId),
    CompletedUtc    DATETIME2 NULL
);
CREATE TABLE dbo.MemberEarnings (
    EarningId         INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MemberEarnings PRIMARY KEY,
    BookingId         INT NOT NULL CONSTRAINT FK_Earnings_Booking REFERENCES dbo.Bookings(BookingId),
    CONSTRAINT UQ_MemberEarnings_Booking UNIQUE (BookingId),
    MemberUserId      INT NOT NULL CONSTRAINT FK_Earnings_Member REFERENCES dbo.Users(UserId),
    RentalAmount      DECIMAL(18,2) NOT NULL,
    CommissionRate    DECIMAL(5,2) NOT NULL,
    CommissionAmount  DECIMAL(18,2) NOT NULL,
    GrossNet          DECIMAL(18,2) NOT NULL,
    Adjustments       DECIMAL(18,2) NOT NULL CONSTRAINT DF_Earnings_Adj DEFAULT 0,
    NetAmount         AS (GrossNet + Adjustments) PERSISTED,
    Status            NVARCHAR(20) NOT NULL CONSTRAINT CK_Earnings_Status CHECK (Status IN (N'Pending', N'Approved', N'Available', N'On hold', N'Requested', N'Paid', N'Cancelled')),
    AvailableFromUtc  DATETIME2 NULL,
    PayoutId          INT NULL CONSTRAINT FK_Earnings_Payout REFERENCES dbo.MemberPayouts(PayoutId),
    CreatedUtc        DATETIME2 NOT NULL CONSTRAINT DF_Earnings_Created DEFAULT SYSUTCDATETIME(),
    UpdatedUtc        DATETIME2 NULL
);
CREATE TABLE dbo.FinancialAdjustments (
    Id           BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FinancialAdjustments PRIMARY KEY,
    Kind         NVARCHAR(30) NOT NULL,
    BookingId    INT NULL CONSTRAINT FK_FinAdj_Booking REFERENCES dbo.Bookings(BookingId),
    MemberUserId INT NULL CONSTRAINT FK_FinAdj_Member REFERENCES dbo.Users(UserId),
    Amount       DECIMAL(18,2) NOT NULL,
    Reason       NVARCHAR(600) NOT NULL,
    ActorType    NVARCHAR(10) NOT NULL,
    ActorId      INT NULL,
    CreatedUtc   DATETIME2 NOT NULL CONSTRAINT DF_FinAdj_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.InvoiceRecords (
    InvoiceId   INT IDENTITY(18000,1) NOT NULL CONSTRAINT PK_InvoiceRecords PRIMARY KEY,
    InvoiceNo   AS (N'INV-' + CAST(InvoiceId AS NVARCHAR(10))) PERSISTED,
    BookingId   INT NOT NULL CONSTRAINT FK_Invoices_Booking REFERENCES dbo.Bookings(BookingId),
    PaymentId   INT NOT NULL CONSTRAINT FK_Invoices_Payment REFERENCES dbo.Payments(PaymentId),
    CONSTRAINT UQ_Invoices_Payment UNIQUE (PaymentId),
    NetAmount   DECIMAL(18,2) NOT NULL,
    VatAmount   DECIMAL(18,2) NOT NULL,
    TotalAmount DECIMAL(18,2) NOT NULL,
    IssuedUtc   DATETIME2 NOT NULL CONSTRAINT DF_Invoices_Issued DEFAULT SYSUTCDATETIME()
);
GO

/* ---------- Disputes and reviews ---------- */
CREATE TABLE dbo.Disputes (
    DisputeId      INT IDENTITY(1040,1) NOT NULL CONSTRAINT PK_Disputes PRIMARY KEY,
    DisputeRef     AS (N'DS-' + CAST(DisputeId AS NVARCHAR(10))) PERSISTED,
    BookingId      INT NOT NULL CONSTRAINT FK_Disputes_Booking REFERENCES dbo.Bookings(BookingId),
    RaisedByType   NVARCHAR(10) NOT NULL,
    RaisedById     INT NULL,
    AgainstUserId  INT NULL CONSTRAINT FK_Disputes_Against REFERENCES dbo.Users(UserId),
    DisputeType    NVARCHAR(40) NOT NULL,
    ClaimAmount    DECIMAL(18,2) NOT NULL CONSTRAINT CK_Disputes_Claim CHECK (ClaimAmount >= 0),
    Description    NVARCHAR(2000) NOT NULL,
    Status         NVARCHAR(20) NOT NULL CONSTRAINT DF_Disputes_Status DEFAULT N'Open' CONSTRAINT CK_Disputes_Status CHECK (Status IN (N'Open', N'Under Review', N'Resolved', N'Rejected')),
    DecisionDueUtc DATETIME2 NOT NULL,
    CreatedUtc     DATETIME2 NOT NULL CONSTRAINT DF_Disputes_Created DEFAULT SYSUTCDATETIME(),
    ClosedUtc      DATETIME2 NULL
);
ALTER TABLE dbo.DepositTransactions ADD CONSTRAINT FK_DepositTx_Dispute FOREIGN KEY (DisputeId) REFERENCES dbo.Disputes(DisputeId);
CREATE TABLE dbo.DisputeEvidence (
    EvidenceId    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DisputeEvidence PRIMARY KEY,
    DisputeId     INT NOT NULL CONSTRAINT FK_Evidence_Dispute REFERENCES dbo.Disputes(DisputeId),
    FileId        UNIQUEIDENTIFIER NULL CONSTRAINT FK_Evidence_File REFERENCES dbo.StoredFiles(FileId),
    Note          NVARCHAR(2000) NULL,
    ByType        NVARCHAR(10) NOT NULL,
    ById          INT NULL,
    ByName        NVARCHAR(120) NULL,
    CreatedUtc    DATETIME2 NOT NULL CONSTRAINT DF_Evidence_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.DisputeResolutions (
    ResolutionId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DisputeResolutions PRIMARY KEY,
    DisputeId     INT NOT NULL CONSTRAINT FK_Resolutions_Dispute REFERENCES dbo.Disputes(DisputeId),
    CONSTRAINT UQ_DisputeResolutions UNIQUE (DisputeId),
    Decision      NVARCHAR(40) NOT NULL,
    DeductAmount  DECIMAL(18,2) NOT NULL CONSTRAINT CK_Resolutions_Deduct CHECK (DeductAmount >= 0),
    ReleaseAmount DECIMAL(18,2) NOT NULL CONSTRAINT CK_Resolutions_Release CHECK (ReleaseAmount >= 0),
    Reason        NVARCHAR(2000) NOT NULL,
    StaffId       INT NOT NULL CONSTRAINT FK_Resolutions_Staff REFERENCES dbo.StaffAccounts(StaffId),
    CreatedUtc    DATETIME2 NOT NULL CONSTRAINT DF_Resolutions_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.Reviews (
    ReviewId        INT IDENTITY(8800,1) NOT NULL CONSTRAINT PK_Reviews PRIMARY KEY,
    BookingId       INT NOT NULL CONSTRAINT FK_Reviews_Booking REFERENCES dbo.Bookings(BookingId),
    ListingId       INT NOT NULL CONSTRAINT FK_Reviews_Listing REFERENCES dbo.Listings(ListingId),
    AuthorUserId    INT NOT NULL CONSTRAINT FK_Reviews_Author REFERENCES dbo.Users(UserId),
    SubjectUserId   INT NULL CONSTRAINT FK_Reviews_Subject REFERENCES dbo.Users(UserId),
    Direction       NVARCHAR(20) NOT NULL CONSTRAINT CK_Reviews_Direction CHECK (Direction IN (N'RenterToOwner', N'OwnerToRenter')),
    ItemRating      TINYINT NOT NULL CONSTRAINT CK_Reviews_Rating CHECK (ItemRating BETWEEN 1 AND 5),
    ServiceRating   TINYINT NULL CONSTRAINT CK_Reviews_Service CHECK (ServiceRating IS NULL OR ServiceRating BETWEEN 1 AND 5),
    Headline        NVARCHAR(80) NOT NULL,
    Body            NVARCHAR(2000) NOT NULL,
    Status          NVARCHAR(20) NOT NULL CONSTRAINT DF_Reviews_Status DEFAULT N'Published' CONSTRAINT CK_Reviews_Status CHECK (Status IN (N'Published', N'Pending', N'Reported', N'Hidden')),
    EditableUntilUtc DATETIME2 NOT NULL,
    CreatedUtc      DATETIME2 NOT NULL CONSTRAINT DF_Reviews_Created DEFAULT SYSUTCDATETIME(),
    UpdatedUtc      DATETIME2 NULL,
    CONSTRAINT UQ_Reviews_Booking UNIQUE (BookingId, Direction)
);
CREATE TABLE dbo.ReviewResponses (
    ResponseId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ReviewResponses PRIMARY KEY,
    ReviewId   INT NOT NULL CONSTRAINT FK_Responses_Review REFERENCES dbo.Reviews(ReviewId),
    CONSTRAINT UQ_ReviewResponses UNIQUE (ReviewId),
    UserId     INT NOT NULL CONSTRAINT FK_Responses_User REFERENCES dbo.Users(UserId),
    Body       NVARCHAR(1000) NOT NULL,
    CreatedUtc DATETIME2 NOT NULL CONSTRAINT DF_Responses_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.ReviewReports (
    ReportId    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ReviewReports PRIMARY KEY,
    ReviewId    INT NOT NULL CONSTRAINT FK_ReviewReports_Review REFERENCES dbo.Reviews(ReviewId),
    ReporterUserId INT NULL CONSTRAINT FK_ReviewReports_User REFERENCES dbo.Users(UserId),
    Reason      NVARCHAR(600) NOT NULL,
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_ReviewReports_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.ModerationActions (
    ActionId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ModerationActions PRIMARY KEY,
    TargetType NVARCHAR(20) NOT NULL,
    TargetId   INT NOT NULL,
    Decision   NVARCHAR(100) NOT NULL,
    Reason     NVARCHAR(1000) NOT NULL,
    StaffId    INT NOT NULL CONSTRAINT FK_Moderation_Staff REFERENCES dbo.StaffAccounts(StaffId),
    CreatedUtc DATETIME2 NOT NULL CONSTRAINT DF_Moderation_Created DEFAULT SYSUTCDATETIME()
);
GO

/* ---------- Messaging and notifications ---------- */
CREATE TABLE dbo.Conversations (
    ConversationId INT IDENTITY(7700,1) NOT NULL CONSTRAINT PK_Conversations PRIMARY KEY,
    BookingId      INT NULL CONSTRAINT FK_Conversations_Booking REFERENCES dbo.Bookings(BookingId),
    ListingId      INT NULL CONSTRAINT FK_Conversations_Listing REFERENCES dbo.Listings(ListingId),
    RenterUserId   INT NOT NULL CONSTRAINT FK_Conversations_Renter REFERENCES dbo.Users(UserId),
    OwnerUserId    INT NULL CONSTRAINT FK_Conversations_Owner REFERENCES dbo.Users(UserId),
    IsRentlyOwner  BIT NOT NULL CONSTRAINT DF_Conversations_Rently DEFAULT 0,
    Status         NVARCHAR(20) NOT NULL CONSTRAINT DF_Conversations_Status DEFAULT N'Open' CONSTRAINT CK_Conversations_Status CHECK (Status IN (N'Open', N'Reported', N'Closed')),
    CreatedUtc     DATETIME2 NOT NULL CONSTRAINT DF_Conversations_Created DEFAULT SYSUTCDATETIME(),
    LastMessageUtc DATETIME2 NOT NULL CONSTRAINT DF_Conversations_Last DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.Messages (
    MessageId      BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Messages PRIMARY KEY,
    ConversationId INT NOT NULL CONSTRAINT FK_Messages_Conversation REFERENCES dbo.Conversations(ConversationId),
    SenderUserId   INT NULL CONSTRAINT FK_Messages_User REFERENCES dbo.Users(UserId),
    SenderStaffId  INT NULL CONSTRAINT FK_Messages_Staff REFERENCES dbo.StaffAccounts(StaffId),
    Body           NVARCHAR(2000) NOT NULL,
    IsSystem       BIT NOT NULL CONSTRAINT DF_Messages_System DEFAULT 0,
    IsRemoved      BIT NOT NULL CONSTRAINT DF_Messages_Removed DEFAULT 0,
    IsReported     BIT NOT NULL CONSTRAINT DF_Messages_Reported DEFAULT 0,
    ReportReason   NVARCHAR(300) NULL,
    ReadUtc        DATETIME2 NULL,
    CreatedUtc     DATETIME2 NOT NULL CONSTRAINT DF_Messages_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.NotificationTemplates (
    TemplateId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_NotificationTemplates PRIMARY KEY,
    EventKey    NVARCHAR(60) NOT NULL,
    Channel     NVARCHAR(10) NOT NULL CONSTRAINT CK_Templates_Channel CHECK (Channel IN (N'Email', N'SMS', N'In-app')),
    Audience    NVARCHAR(20) NOT NULL CONSTRAINT CK_Templates_Audience CHECK (Audience IN (N'Customer', N'Member', N'Admin')),
    Language    NVARCHAR(5)  NOT NULL CONSTRAINT DF_Templates_Language DEFAULT N'en' CONSTRAINT CK_Templates_Language CHECK (Language IN (N'en', N'ar')),
    Name        NVARCHAR(120) NOT NULL,
    Subject     NVARCHAR(200) NULL,
    Body        NVARCHAR(4000) NOT NULL,
    Status      NVARCHAR(10) NOT NULL CONSTRAINT DF_Templates_Status DEFAULT N'Active' CONSTRAINT CK_Templates_Status CHECK (Status IN (N'Active', N'Draft')),
    UpdatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_Templates_Updated DEFAULT SYSUTCDATETIME(),
    UpdatedBy   NVARCHAR(120) NULL,
    IsDeleted   BIT NOT NULL CONSTRAINT DF_Templates_Deleted DEFAULT 0
);
CREATE TABLE dbo.Notifications (
    NotificationId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Notifications PRIMARY KEY,
    UserId      INT NULL CONSTRAINT FK_Notifications_User REFERENCES dbo.Users(UserId),
    StaffId     INT NULL CONSTRAINT FK_Notifications_Staff REFERENCES dbo.StaffAccounts(StaffId),
    Audience    NVARCHAR(20) NOT NULL,
    EventKey    NVARCHAR(60) NOT NULL,
    Title       NVARCHAR(200) NOT NULL,
    Body        NVARCHAR(2000) NOT NULL,
    Link        NVARCHAR(300) NULL,
    IsRead      BIT NOT NULL CONSTRAINT DF_Notifications_Read DEFAULT 0,
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_Notifications_Created DEFAULT SYSUTCDATETIME(),
    IsDeleted   BIT NOT NULL CONSTRAINT DF_Notifications_Deleted DEFAULT 0
);
/* Email/SMS outbox and delivery log (EmailLogs and SMSLogs are views over this table). */
CREATE TABLE dbo.NotificationDeliveryLogs (
    DeliveryId   BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_NotificationDeliveryLogs PRIMARY KEY,
    Channel      NVARCHAR(10) NOT NULL CONSTRAINT CK_Delivery_Channel CHECK (Channel IN (N'Email', N'SMS')),
    EventKey     NVARCHAR(60) NOT NULL,
    Recipient    NVARCHAR(256) NOT NULL,
    Audience     NVARCHAR(20) NOT NULL,
    Subject      NVARCHAR(200) NULL,
    Body         NVARCHAR(4000) NOT NULL,
    Status       NVARCHAR(10) NOT NULL CONSTRAINT CK_Delivery_Status CHECK (Status IN (N'Queued', N'Sent', N'Failed', N'Skipped')),
    Attempts     INT NOT NULL CONSTRAINT DF_Delivery_Attempts DEFAULT 0,
    LastError    NVARCHAR(400) NULL,
    NextAttemptUtc DATETIME2 NOT NULL CONSTRAINT DF_Delivery_Next DEFAULT SYSUTCDATETIME(),
    CreatedUtc   DATETIME2 NOT NULL CONSTRAINT DF_Delivery_Created DEFAULT SYSUTCDATETIME(),
    SentUtc      DATETIME2 NULL
);
CREATE TABLE dbo.ReminderLog (
    BookingId  INT NOT NULL CONSTRAINT FK_ReminderLog_Booking REFERENCES dbo.Bookings(BookingId),
    Reminder   NVARCHAR(40) NOT NULL,
    SentUtc    DATETIME2 NOT NULL CONSTRAINT DF_ReminderLog_Sent DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_ReminderLog PRIMARY KEY (BookingId, Reminder)
);
GO

/* ---------- CMS ---------- */
CREATE TABLE dbo.WebsitePages (
    PageId          INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_WebsitePages PRIMARY KEY,
    Slug            NVARCHAR(80)  NOT NULL CONSTRAINT UQ_WebsitePages_Slug UNIQUE,
    Title           NVARCHAR(150) NOT NULL,
    Intro           NVARCHAR(500) NULL,
    Body            NVARCHAR(MAX) NOT NULL,
    DraftBody       NVARCHAR(MAX) NULL,
    TitleAr         NVARCHAR(150) NULL,
    IntroAr         NVARCHAR(500) NULL,
    BodyAr          NVARCHAR(MAX) NULL,
    MetaTitle       NVARCHAR(120) NULL,
    MetaDescription NVARCHAR(300) NULL,
    Status          NVARCHAR(20) NOT NULL CONSTRAINT DF_WebsitePages_Status DEFAULT N'Published' CONSTRAINT CK_WebsitePages_Status CHECK (Status IN (N'Draft', N'Published', N'Scheduled')),
    PublishAtUtc    DATETIME2 NULL,
    IsSystem        BIT NOT NULL CONSTRAINT DF_WebsitePages_System DEFAULT 0,
    PageKind        NVARCHAR(20) NOT NULL CONSTRAINT DF_WebsitePages_Kind DEFAULT N'Page',
    FooterColumn    NVARCHAR(30) NULL,
    Version         INT NOT NULL CONSTRAINT DF_WebsitePages_Version DEFAULT 1,
    UpdatedUtc      DATETIME2 NOT NULL CONSTRAINT DF_WebsitePages_Updated DEFAULT SYSUTCDATETIME(),
    UpdatedBy       NVARCHAR(120) NULL,
    IsDeleted       BIT NOT NULL CONSTRAINT DF_WebsitePages_Deleted DEFAULT 0
);
CREATE TABLE dbo.WebsitePageVersions (
    Id         INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_WebsitePageVersions PRIMARY KEY,
    PageId     INT NOT NULL CONSTRAINT FK_PageVersions_Page REFERENCES dbo.WebsitePages(PageId),
    Version    INT NOT NULL,
    Title      NVARCHAR(150) NOT NULL,
    Body       NVARCHAR(MAX) NOT NULL,
    CreatedBy  NVARCHAR(120) NULL,
    CreatedUtc DATETIME2 NOT NULL CONSTRAINT DF_PageVersions_Created DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.HomepageSections (
    SectionKey NVARCHAR(40) NOT NULL CONSTRAINT PK_HomepageSections PRIMARY KEY,
    Title      NVARCHAR(150) NOT NULL,
    Subtitle   NVARCHAR(300) NULL,
    TitleAr    NVARCHAR(150) NULL,
    SubtitleAr NVARCHAR(300) NULL,
    IsVisible  BIT NOT NULL CONSTRAINT DF_HomepageSections_Visible DEFAULT 1,
    SortOrder  INT NOT NULL
);
CREATE TABLE dbo.HomepageBanners (
    BannerId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_HomepageBanners PRIMARY KEY,
    Title      NVARCHAR(120) NOT NULL,
    Subtitle   NVARCHAR(300) NULL,
    TitleAr    NVARCHAR(120) NULL,
    SubtitleAr NVARCHAR(300) NULL,
    PromoCode  NVARCHAR(30) NULL,
    LinkUrl    NVARCHAR(300) NOT NULL,
    Placement  NVARCHAR(40) NOT NULL,
    FileId     UNIQUEIDENTIFIER NULL CONSTRAINT FK_Banners_File REFERENCES dbo.StoredFiles(FileId),
    StaticPath NVARCHAR(200) NULL,
    StartDate  DATE NULL,
    EndDate    DATE NULL,
    Audience   NVARCHAR(30) NOT NULL CONSTRAINT DF_Banners_Audience DEFAULT N'Everyone',
    Status     NVARCHAR(20) NOT NULL CONSTRAINT DF_Banners_Status DEFAULT N'Published' CONSTRAINT CK_Banners_Status CHECK (Status IN (N'Published', N'Draft')),
    Clicks     INT NOT NULL CONSTRAINT DF_Banners_Clicks DEFAULT 0,
    SortOrder  INT NOT NULL CONSTRAINT DF_Banners_Sort DEFAULT 0,
    IsDeleted  BIT NOT NULL CONSTRAINT DF_Banners_Deleted DEFAULT 0
);
CREATE TABLE dbo.FeaturedCategories (
    CategoryId    INT NOT NULL CONSTRAINT PK_FeaturedCategories PRIMARY KEY CONSTRAINT FK_FeaturedCategories_Category REFERENCES dbo.Categories(CategoryId),
    SortOrder     INT NOT NULL,
    FeaturedUntil DATE NULL
);
CREATE TABLE dbo.FeaturedListings (
    ListingId     INT NOT NULL CONSTRAINT PK_FeaturedListings PRIMARY KEY CONSTRAINT FK_FeaturedListings_Listing REFERENCES dbo.Listings(ListingId),
    SortOrder     INT NOT NULL,
    FeaturedUntil DATE NULL
);
CREATE TABLE dbo.Promotions (
    PromotionId    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Promotions PRIMARY KEY,
    Name           NVARCHAR(100) NOT NULL,
    Code           NVARCHAR(30) NOT NULL CONSTRAINT UQ_Promotions_Code UNIQUE,
    DiscountType   NVARCHAR(10) NOT NULL CONSTRAINT CK_Promotions_Type CHECK (DiscountType IN (N'Percent', N'Amount')),
    DiscountValue  DECIMAL(18,2) NOT NULL CONSTRAINT CK_Promotions_Value CHECK (DiscountValue > 0),
    AppliesTo      NVARCHAR(30) NOT NULL CONSTRAINT CK_Promotions_Applies CHECK (AppliesTo IN (N'All items', N'Rently-owned items', N'Category')),
    CategoryId     INT NULL CONSTRAINT FK_Promotions_Category REFERENCES dbo.Categories(CategoryId),
    MinAmount      DECIMAL(18,2) NULL,
    MinDays        INT NULL,
    StartDate      DATE NOT NULL,
    EndDate        DATE NOT NULL,
    Status         NVARCHAR(20) NOT NULL CONSTRAINT DF_Promotions_Status DEFAULT N'Active' CONSTRAINT CK_Promotions_Status CHECK (Status IN (N'Active', N'Paused')),
    SectionText    NVARCHAR(300) NULL,
    Uses           INT NOT NULL CONSTRAINT DF_Promotions_Uses DEFAULT 0,
    CONSTRAINT CK_Promotions_Dates CHECK (EndDate >= StartDate),
    CONSTRAINT CK_Promotions_Percent CHECK (DiscountType <> N'Percent' OR DiscountValue <= 90)
);
CREATE TABLE dbo.Faq (
    FaqId          INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Faq PRIMARY KEY,
    Category       NVARCHAR(30) NOT NULL,
    Question       NVARCHAR(300) NOT NULL,
    Answer         NVARCHAR(2000) NOT NULL,
    QuestionAr     NVARCHAR(300) NULL,
    AnswerAr       NVARCHAR(2000) NULL,
    SortOrder      INT NOT NULL,
    ShowOnHomepage BIT NOT NULL CONSTRAINT DF_Faq_Home DEFAULT 0,
    Status         NVARCHAR(20) NOT NULL CONSTRAINT DF_Faq_Status DEFAULT N'Published' CONSTRAINT CK_Faq_Status CHECK (Status IN (N'Published', N'Draft')),
    IsDeleted      BIT NOT NULL CONSTRAINT DF_Faq_Deleted DEFAULT 0
);
CREATE TABLE dbo.FooterLinks (
    LinkId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FooterLinks PRIMARY KEY,
    ColumnName NVARCHAR(30) NOT NULL,
    Label      NVARCHAR(60) NOT NULL,
    LabelAr    NVARCHAR(60) NULL,
    Url        NVARCHAR(300) NOT NULL,
    SortOrder  INT NOT NULL
);
GO

/* ---------- Audit, security and backups ---------- */
CREATE TABLE dbo.AuditLogs (
    AuditId     BIGINT IDENTITY(90000,1) NOT NULL CONSTRAINT PK_AuditLogs PRIMARY KEY,
    CreatedUtc  DATETIME2 NOT NULL CONSTRAINT DF_AuditLogs_Created DEFAULT SYSUTCDATETIME(),
    ActorType   NVARCHAR(10) NOT NULL CONSTRAINT CK_AuditLogs_Actor CHECK (ActorType IN (N'Admin', N'User', N'System')),
    ActorId     INT NULL,
    ActorName   NVARCHAR(120) NOT NULL,
    Action      NVARCHAR(150) NOT NULL,
    Module      NVARCHAR(40) NOT NULL,
    RecordRef   NVARCHAR(60) NULL,
    OldValue    NVARCHAR(1000) NULL,
    NewValue    NVARCHAR(1000) NULL,
    Outcome     NVARCHAR(20) NOT NULL CONSTRAINT DF_AuditLogs_Outcome DEFAULT N'Success',
    Ip          NVARCHAR(64) NULL,
    UserAgent   NVARCHAR(300) NULL
);
CREATE TABLE dbo.SecurityEvents (
    EventId    BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SecurityEvents PRIMARY KEY,
    CreatedUtc DATETIME2 NOT NULL CONSTRAINT DF_SecurityEvents_Created DEFAULT SYSUTCDATETIME(),
    EventType  NVARCHAR(60) NOT NULL,
    Subject    NVARCHAR(256) NULL,
    Ip         NVARCHAR(64) NULL,
    Path       NVARCHAR(300) NULL,
    Details    NVARCHAR(1000) NULL
);
CREATE TABLE dbo.BackupHistory (
    BackupId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_BackupHistory PRIMARY KEY,
    BackupName NVARCHAR(200) NOT NULL,
    BackupType NVARCHAR(20) NOT NULL,
    StartedUtc DATETIME2 NOT NULL CONSTRAINT DF_BackupHistory_Started DEFAULT SYSUTCDATETIME(),
    Status     NVARCHAR(20) NOT NULL,
    Details    NVARCHAR(600) NULL,
    ByStaffId  INT NULL CONSTRAINT FK_BackupHistory_Staff REFERENCES dbo.StaffAccounts(StaffId)
);
GO
