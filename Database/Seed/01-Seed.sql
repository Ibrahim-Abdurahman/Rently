/* Rently — reference data. Contains no users, listings or transactions (no mock data).
   Safe to run once after Schema scripts. Default settings are inserted by the application at start-up. */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (1, N'Initial schema');
INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (2, N'Arabic content columns and template language');
INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (3, N'Listing status-changed notification template');
INSERT INTO dbo.SetupState (Id, IsInitialized) VALUES (1, 0);

/* Permissions */
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Dashboard.View', N'Dashboard', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Dashboard.Create', N'Dashboard', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Dashboard.Edit', N'Dashboard', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Dashboard.Delete', N'Dashboard', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Dashboard.Approve', N'Dashboard', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Dashboard.Export', N'Dashboard', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Users.View', N'Users', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Users.Create', N'Users', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Users.Edit', N'Users', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Users.Delete', N'Users', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Users.Approve', N'Users', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Users.Export', N'Users', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Members.View', N'Members', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Members.Create', N'Members', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Members.Edit', N'Members', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Members.Delete', N'Members', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Members.Approve', N'Members', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Members.Export', N'Members', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Staff.View', N'Staff', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Staff.Create', N'Staff', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Staff.Edit', N'Staff', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Staff.Delete', N'Staff', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Staff.Approve', N'Staff', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Staff.Export', N'Staff', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Roles.View', N'Roles', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Roles.Create', N'Roles', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Roles.Edit', N'Roles', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Roles.Delete', N'Roles', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Roles.Approve', N'Roles', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Roles.Export', N'Roles', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Categories.View', N'Categories', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Categories.Create', N'Categories', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Categories.Edit', N'Categories', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Categories.Delete', N'Categories', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Categories.Approve', N'Categories', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Categories.Export', N'Categories', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Listings.View', N'Listings', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Listings.Create', N'Listings', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Listings.Edit', N'Listings', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Listings.Delete', N'Listings', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Listings.Approve', N'Listings', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Listings.Export', N'Listings', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Inventory.View', N'Inventory', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Inventory.Create', N'Inventory', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Inventory.Edit', N'Inventory', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Inventory.Delete', N'Inventory', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Inventory.Approve', N'Inventory', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Inventory.Export', N'Inventory', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Locations.View', N'Locations', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Locations.Create', N'Locations', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Locations.Edit', N'Locations', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Locations.Delete', N'Locations', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Locations.Approve', N'Locations', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Locations.Export', N'Locations', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Bookings.View', N'Bookings', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Bookings.Create', N'Bookings', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Bookings.Edit', N'Bookings', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Bookings.Delete', N'Bookings', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Bookings.Approve', N'Bookings', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Bookings.Export', N'Bookings', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Operations.View', N'Operations', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Operations.Create', N'Operations', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Operations.Edit', N'Operations', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Operations.Delete', N'Operations', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Operations.Approve', N'Operations', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Operations.Export', N'Operations', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Extensions.View', N'Extensions', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Extensions.Create', N'Extensions', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Extensions.Edit', N'Extensions', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Extensions.Delete', N'Extensions', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Extensions.Approve', N'Extensions', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Extensions.Export', N'Extensions', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Disputes.View', N'Disputes', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Disputes.Create', N'Disputes', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Disputes.Edit', N'Disputes', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Disputes.Delete', N'Disputes', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Disputes.Approve', N'Disputes', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Disputes.Export', N'Disputes', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payments.View', N'Payments', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payments.Create', N'Payments', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payments.Edit', N'Payments', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payments.Delete', N'Payments', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payments.Approve', N'Payments', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payments.Export', N'Payments', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Refunds.View', N'Refunds', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Refunds.Create', N'Refunds', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Refunds.Edit', N'Refunds', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Refunds.Delete', N'Refunds', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Refunds.Approve', N'Refunds', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Refunds.Export', N'Refunds', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Deposits.View', N'Deposits', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Deposits.Create', N'Deposits', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Deposits.Edit', N'Deposits', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Deposits.Delete', N'Deposits', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Deposits.Approve', N'Deposits', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Deposits.Export', N'Deposits', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Commissions.View', N'Commissions', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Commissions.Create', N'Commissions', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Commissions.Edit', N'Commissions', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Commissions.Delete', N'Commissions', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Commissions.Approve', N'Commissions', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Commissions.Export', N'Commissions', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Earnings.View', N'Earnings', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Earnings.Create', N'Earnings', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Earnings.Edit', N'Earnings', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Earnings.Delete', N'Earnings', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Earnings.Approve', N'Earnings', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Earnings.Export', N'Earnings', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payouts.View', N'Payouts', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payouts.Create', N'Payouts', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payouts.Edit', N'Payouts', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payouts.Delete', N'Payouts', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payouts.Approve', N'Payouts', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Payouts.Export', N'Payouts', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reviews.View', N'Reviews', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reviews.Create', N'Reviews', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reviews.Edit', N'Reviews', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reviews.Delete', N'Reviews', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reviews.Approve', N'Reviews', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reviews.Export', N'Reviews', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Messages.View', N'Messages', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Messages.Create', N'Messages', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Messages.Edit', N'Messages', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Messages.Delete', N'Messages', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Messages.Approve', N'Messages', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Messages.Export', N'Messages', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Notifications.View', N'Notifications', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Notifications.Create', N'Notifications', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Notifications.Edit', N'Notifications', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Notifications.Delete', N'Notifications', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Notifications.Approve', N'Notifications', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Notifications.Export', N'Notifications', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Cms.View', N'Cms', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Cms.Create', N'Cms', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Cms.Edit', N'Cms', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Cms.Delete', N'Cms', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Cms.Approve', N'Cms', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Cms.Export', N'Cms', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reports.View', N'Reports', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reports.Create', N'Reports', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reports.Edit', N'Reports', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reports.Delete', N'Reports', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reports.Approve', N'Reports', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Reports.Export', N'Reports', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Settings.View', N'Settings', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Settings.Create', N'Settings', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Settings.Edit', N'Settings', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Settings.Delete', N'Settings', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Settings.Approve', N'Settings', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Settings.Export', N'Settings', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'AuditLogs.View', N'AuditLogs', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'AuditLogs.Create', N'AuditLogs', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'AuditLogs.Edit', N'AuditLogs', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'AuditLogs.Delete', N'AuditLogs', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'AuditLogs.Approve', N'AuditLogs', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'AuditLogs.Export', N'AuditLogs', N'Export');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Backup.View', N'Backup', N'View');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Backup.Create', N'Backup', N'Create');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Backup.Edit', N'Backup', N'Edit');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Backup.Delete', N'Backup', N'Delete');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Backup.Approve', N'Backup', N'Approve');
INSERT INTO dbo.Permissions (Code, Module, Action) VALUES (N'Backup.Export', N'Backup', N'Export');

/* Roles */
INSERT INTO dbo.Roles (Name, Description, IsSystem, IsSuperAdmin, RestrictFinancial, RestrictSensitive) VALUES (N'Super Admin', N'Full access to every module. Cannot be deleted.', 1, 1, 0, 0);
INSERT INTO dbo.Roles (Name, Description, IsSystem, IsSuperAdmin, RestrictFinancial, RestrictSensitive) VALUES (N'Operations Manager', N'Bookings, pickups, returns, inventory, listings and disputes.', 1, 0, 0, 0);
INSERT INTO dbo.RolePermissions (RoleId, PermissionId) SELECT r.RoleId, p.PermissionId FROM dbo.Roles r CROSS JOIN dbo.Permissions p WHERE r.Name = N'Operations Manager' AND p.Module IN (N'Dashboard',N'Bookings',N'Operations',N'Extensions',N'Inventory',N'Locations',N'Listings',N'Categories',N'Disputes',N'Reviews',N'Messages',N'Users',N'Members',N'Reports',N'Notifications') AND p.Action IN (N'View',N'Create',N'Edit',N'Approve',N'Export');
INSERT INTO dbo.Roles (Name, Description, IsSystem, IsSuperAdmin, RestrictFinancial, RestrictSensitive) VALUES (N'Finance Manager', N'Payments, refunds, deposits, commission, earnings and payouts.', 1, 0, 0, 0);
INSERT INTO dbo.RolePermissions (RoleId, PermissionId) SELECT r.RoleId, p.PermissionId FROM dbo.Roles r CROSS JOIN dbo.Permissions p WHERE r.Name = N'Finance Manager' AND p.Module IN (N'Dashboard',N'Payments',N'Refunds',N'Deposits',N'Commissions',N'Earnings',N'Payouts',N'Reports',N'Bookings',N'Disputes') AND p.Action IN (N'View',N'Create',N'Edit',N'Approve',N'Export');
INSERT INTO dbo.Roles (Name, Description, IsSystem, IsSuperAdmin, RestrictFinancial, RestrictSensitive) VALUES (N'Listing Manager', N'Member applications, listing approvals and categories.', 1, 0, 1, 0);
INSERT INTO dbo.RolePermissions (RoleId, PermissionId) SELECT r.RoleId, p.PermissionId FROM dbo.Roles r CROSS JOIN dbo.Permissions p WHERE r.Name = N'Listing Manager' AND p.Module IN (N'Dashboard',N'Members',N'Listings',N'Categories',N'Reviews',N'Users') AND p.Action IN (N'View',N'Create',N'Edit',N'Approve',N'Export');
INSERT INTO dbo.Roles (Name, Description, IsSystem, IsSuperAdmin, RestrictFinancial, RestrictSensitive) VALUES (N'Support Agent', N'Customer support: view bookings and users, handle messages and issues.', 1, 0, 1, 1);
INSERT INTO dbo.RolePermissions (RoleId, PermissionId) SELECT r.RoleId, p.PermissionId FROM dbo.Roles r CROSS JOIN dbo.Permissions p WHERE r.Name = N'Support Agent' AND p.Module IN (N'Dashboard',N'Bookings',N'Users',N'Messages',N'Operations',N'Reviews',N'Notifications') AND p.Action IN (N'View',N'Edit');
INSERT INTO dbo.Roles (Name, Description, IsSystem, IsSuperAdmin, RestrictFinancial, RestrictSensitive) VALUES (N'Content Editor', N'Website content, banners, FAQ and promotions.', 1, 0, 1, 1);
INSERT INTO dbo.RolePermissions (RoleId, PermissionId) SELECT r.RoleId, p.PermissionId FROM dbo.Roles r CROSS JOIN dbo.Permissions p WHERE r.Name = N'Content Editor' AND p.Module IN (N'Dashboard',N'Cms',N'Categories') AND p.Action IN (N'View',N'Create',N'Edit',N'Approve',N'Export');

/* Categories */
-- Emirates (QA F-10): admin-managed served areas. Mirrored into the locations.emirates setting below.
INSERT INTO dbo.Emirates (NameEn, NameAr, SortOrder, IsActive) VALUES
    (N'Abu Dhabi', N'أبوظبي', 1, 1), (N'Dubai', N'دبي', 2, 1), (N'Sharjah', N'الشارقة', 3, 1),
    (N'Ajman', N'عجمان', 4, 1), (N'Umm Al Quwain', N'أم القيوين', 5, 1), (N'Ras Al Khaimah', N'رأس الخيمة', 6, 1), (N'Fujairah', N'الفجيرة', 7, 1);
INSERT INTO dbo.SystemSettings ([Key], Category, Value, IsSecret, UpdatedBy) VALUES (N'locations.emirates', N'locations', N'Abu Dhabi|Dubai|Sharjah|Ajman|Umm Al Quwain|Ras Al Khaimah|Fujairah', 0, N'System');

-- Currencies. The platform (base) currency is chosen on Settings > General (IsBase); customers pay in their country's currency at admin-entered manual rates.
INSERT INTO dbo.Currencies (Code, NameEn, NameAr, Symbol, DecimalPlaces, RateToBase, IsBase, IsActive, SortOrder, UpdatedUtc) VALUES
    ('AED', N'UAE Dirham', N'درهم إماراتي', N'AED', 2, 1.000000, 1, 1, 1, SYSUTCDATETIME()),
    ('SAR', N'Saudi Riyal', N'ريال سعودي', N'SAR', 2, 0.980000, 0, 1, 2, SYSUTCDATETIME()),
    ('QAR', N'Qatari Riyal', N'ريال قطري', N'QAR', 2, 1.009000, 0, 1, 3, SYSUTCDATETIME()),
    ('OMR', N'Omani Rial', N'ريال عماني', N'OMR', 3, 9.540000, 0, 1, 4, SYSUTCDATETIME()),
    ('BHD', N'Bahraini Dinar', N'دينار بحريني', N'BHD', 3, 9.740000, 0, 1, 5, SYSUTCDATETIME()),
    ('KWD', N'Kuwaiti Dinar', N'دينار كويتي', N'KWD', 3, 11.950000, 0, 1, 6, SYSUTCDATETIME()),
    ('USD', N'US Dollar', N'دولار أمريكي', N'$', 2, 3.672500, 0, 1, 7, SYSUTCDATETIME()),
    ('EUR', N'Euro', N'يورو', N'€', 2, 3.950000, 0, 1, 8, SYSUTCDATETIME()),
    ('GBP', N'Pound Sterling', N'جنيه إسترليني', N'£', 2, 4.630000, 0, 1, 9, SYSUTCDATETIME()),
    ('INR', N'Indian Rupee', N'روبية هندية', N'₹', 2, 0.044000, 0, 1, 10, SYSUTCDATETIME()),
    ('BDT', N'Bangladeshi Taka', N'تاكا بنغلاديشية', N'৳', 2, 0.030100, 0, 1, 11, SYSUTCDATETIME());

-- Per-country tax rates (QA F-07), admin-editable. Operating country selects the VAT applied at checkout.
INSERT INTO dbo.TaxRates (Country, NameAr, RatePercent, CurrencyCode, IsActive, SortOrder) VALUES
    (N'United Arab Emirates', N'الإمارات العربية المتحدة', 5.00, 'AED', 1, 1), (N'Saudi Arabia', N'السعودية', 15.00, 'SAR', 1, 2),
    (N'Bahrain', N'البحرين', 10.00, 'BHD', 1, 3), (N'Oman', N'عمان', 5.00, 'OMR', 1, 4), (N'Qatar', N'قطر', 0.00, 'QAR', 1, 5),
    (N'Kuwait', N'الكويت', 0.00, 'KWD', 1, 6), (N'United States', N'الولايات المتحدة', 0.00, 'USD', 1, 7),
    (N'United Kingdom', N'المملكة المتحدة', 0.00, 'GBP', 1, 8), (N'Eurozone', N'منطقة اليورو', 0.00, 'EUR', 1, 9), (N'India', N'الهند', 18.00, 'INR', 1, 10),
    (N'Bangladesh', N'بنغلاديش', 15.00, 'BDT', 1, 11);
INSERT INTO dbo.SystemSettings ([Key], Category, Value, IsSecret, UpdatedBy) VALUES (N'pricing.operatingCountry', N'pricing', N'United Arab Emirates', 0, N'System');

INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'electronics', N'Electronics and Gadgets', N'Laptops, consoles, projectors and smart devices for work trips, gaming weekends and presentations.', N'laptop', N'/images/categories/electronics.svg', 1, 1);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'laptops', N'Laptops', 1 FROM dbo.Categories WHERE Slug = N'electronics';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'tablets', N'Tablets', 2 FROM dbo.Categories WHERE Slug = N'electronics';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'gaming-consoles', N'Gaming consoles', 3 FROM dbo.Categories WHERE Slug = N'electronics';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'projectors', N'Projectors', 4 FROM dbo.Categories WHERE Slug = N'electronics';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'drones', N'Drones', 5 FROM dbo.Categories WHERE Slug = N'electronics';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'cameras', N'Cameras and Photography', N'Bodies, lenses, lighting and stabilisers for shoots, weddings and travel.', N'camera', N'/images/categories/cameras.svg', 2, 1);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'mirrorless-cameras', N'Mirrorless cameras', 1 FROM dbo.Categories WHERE Slug = N'cameras';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'lenses', N'Lenses', 2 FROM dbo.Categories WHERE Slug = N'cameras';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'lighting', N'Lighting', 3 FROM dbo.Categories WHERE Slug = N'cameras';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'gimbals', N'Gimbals', 4 FROM dbo.Categories WHERE Slug = N'cameras';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'action-cameras', N'Action cameras', 5 FROM dbo.Categories WHERE Slug = N'cameras';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'tools', N'Tools and Machinery', N'Drills, washers, generators and ladders for the job you only do once a year.', N'tools', N'/images/categories/tools.svg', 3, 1);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'power-tools', N'Power tools', 1 FROM dbo.Categories WHERE Slug = N'tools';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'pressure-washers', N'Pressure washers', 2 FROM dbo.Categories WHERE Slug = N'tools';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'ladders', N'Ladders', 3 FROM dbo.Categories WHERE Slug = N'tools';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'generators', N'Generators', 4 FROM dbo.Categories WHERE Slug = N'tools';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'garden-tools', N'Garden tools', 5 FROM dbo.Categories WHERE Slug = N'tools';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'furniture', N'Furniture and Home Appliances', N'Short-term furnishing for new apartments, guests and seasonal needs.', N'lamp', N'/images/categories/furniture.svg', 4, 1);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'sofas-seating', N'Sofas and seating', 1 FROM dbo.Categories WHERE Slug = N'furniture';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'beds', N'Beds', 2 FROM dbo.Categories WHERE Slug = N'furniture';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'kitchen-appliances', N'Kitchen appliances', 3 FROM dbo.Categories WHERE Slug = N'furniture';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'air-coolers', N'Air coolers', 4 FROM dbo.Categories WHERE Slug = N'furniture';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'washing-machines', N'Washing machines', 5 FROM dbo.Categories WHERE Slug = N'furniture';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'sports', N'Sports and Fitness', N'Bikes, paddle boards, gym gear and golf sets without the storage problem.', N'bicycle', N'/images/categories/sports.svg', 5, 1);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'bicycles', N'Bicycles', 1 FROM dbo.Categories WHERE Slug = N'sports';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'gym-equipment', N'Gym equipment', 2 FROM dbo.Categories WHERE Slug = N'sports';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'water-sports', N'Water sports', 3 FROM dbo.Categories WHERE Slug = N'sports';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'racket-sports', N'Racket sports', 4 FROM dbo.Categories WHERE Slug = N'sports';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'golf', N'Golf', 5 FROM dbo.Categories WHERE Slug = N'sports';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'events', N'Event Equipment', N'Sound, screens, staging and seating for weddings, launches and majlis gatherings.', N'speaker', N'/images/categories/events.svg', 6, 1);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'sound-systems', N'Sound systems', 1 FROM dbo.Categories WHERE Slug = N'events';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'stages', N'Stages', 2 FROM dbo.Categories WHERE Slug = N'events';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'tents', N'Tents', 3 FROM dbo.Categories WHERE Slug = N'events';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'led-screens', N'LED screens', 4 FROM dbo.Categories WHERE Slug = N'events';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'furniture-hire', N'Furniture hire', 5 FROM dbo.Categories WHERE Slug = N'events';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'party', N'Party Supplies', N'Decor, photo booths and kids'' party equipment for celebrations at home.', N'balloon', N'/images/categories/party.svg', 7, 1);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'decor', N'Decor', 1 FROM dbo.Categories WHERE Slug = N'party';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'bounce-houses', N'Bounce houses', 2 FROM dbo.Categories WHERE Slug = N'party';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'tableware', N'Tableware', 3 FROM dbo.Categories WHERE Slug = N'party';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'photo-booths', N'Photo booths', 4 FROM dbo.Categories WHERE Slug = N'party';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'lighting', N'Lighting', 5 FROM dbo.Categories WHERE Slug = N'party';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'outdoor', N'Outdoor and Camping', N'Tents, grills and desert-ready kits for winter camping in Hatta and Liwa.', N'compass', N'/images/categories/outdoor.svg', 8, 1);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'tents', N'Tents', 1 FROM dbo.Categories WHERE Slug = N'outdoor';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'camping-kits', N'Camping kits', 2 FROM dbo.Categories WHERE Slug = N'outdoor';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'coolers', N'Coolers', 3 FROM dbo.Categories WHERE Slug = N'outdoor';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'bbq-grills', N'BBQ grills', 4 FROM dbo.Categories WHERE Slug = N'outdoor';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'desert-gear', N'Desert gear', 5 FROM dbo.Categories WHERE Slug = N'outdoor';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'vehicles', N'Vehicles and Mobility', N'E-scooters, strollers, mobility aids and roof boxes.', N'scooter', N'/images/categories/vehicles.svg', 9, 0);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'e-scooters', N'E-scooters', 1 FROM dbo.Categories WHERE Slug = N'vehicles';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'mobility-aids', N'Mobility aids', 2 FROM dbo.Categories WHERE Slug = N'vehicles';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'strollers', N'Strollers', 3 FROM dbo.Categories WHERE Slug = N'vehicles';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'car-accessories', N'Car accessories', 4 FROM dbo.Categories WHERE Slug = N'vehicles';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'roof-boxes', N'Roof boxes', 5 FROM dbo.Categories WHERE Slug = N'vehicles';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'fashion', N'Fashion and Accessories', N'Occasion wear, designer bags and accessories for one special night.', N'handbag', N'/images/categories/fashion.svg', 10, 0);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'evening-wear', N'Evening wear', 1 FROM dbo.Categories WHERE Slug = N'fashion';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'kandura-abaya', N'Kandura and abaya', 2 FROM dbo.Categories WHERE Slug = N'fashion';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'bags', N'Bags', 3 FROM dbo.Categories WHERE Slug = N'fashion';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'watches', N'Watches', 4 FROM dbo.Categories WHERE Slug = N'fashion';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'jewellery', N'Jewellery', 5 FROM dbo.Categories WHERE Slug = N'fashion';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'music', N'Musical Instruments', N'Guitars, keyboards, oud and DJ controllers to practise or perform.', N'music-note-beamed', N'/images/categories/music.svg', 11, 0);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'guitars', N'Guitars', 1 FROM dbo.Categories WHERE Slug = N'music';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'keyboards', N'Keyboards', 2 FROM dbo.Categories WHERE Slug = N'music';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'oud', N'Oud', 3 FROM dbo.Categories WHERE Slug = N'music';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'drums', N'Drums', 4 FROM dbo.Categories WHERE Slug = N'music';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'dj-equipment', N'DJ equipment', 5 FROM dbo.Categories WHERE Slug = N'music';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'office', N'Office Equipment', N'Monitors, printers and ergonomic chairs for pop-up offices and projects.', N'printer', N'/images/categories/office.svg', 12, 0);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'printers', N'Printers', 1 FROM dbo.Categories WHERE Slug = N'office';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'monitors', N'Monitors', 2 FROM dbo.Categories WHERE Slug = N'office';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'desks-chairs', N'Desks and chairs', 3 FROM dbo.Categories WHERE Slug = N'office';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'conference-kits', N'Conference kits', 4 FROM dbo.Categories WHERE Slug = N'office';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'shredders', N'Shredders', 5 FROM dbo.Categories WHERE Slug = N'office';
INSERT INTO dbo.Categories (Slug, Name, Description, Icon, ImagePath, SortOrder, IsFeatured) VALUES (N'other', N'Other Items', N'Luggage, baby gear and everything else worth borrowing instead of buying.', N'box-seam', N'/images/categories/other.svg', 13, 0);
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'baby-gear', N'Baby gear', 1 FROM dbo.Categories WHERE Slug = N'other';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'medical-equipment', N'Medical equipment', 2 FROM dbo.Categories WHERE Slug = N'other';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'luggage', N'Luggage', 3 FROM dbo.Categories WHERE Slug = N'other';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'seasonal', N'Seasonal', 4 FROM dbo.Categories WHERE Slug = N'other';
INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, SortOrder) SELECT CategoryId, N'miscellaneous', N'Miscellaneous', 5 FROM dbo.Categories WHERE Slug = N'other';
INSERT INTO dbo.FeaturedCategories (CategoryId, SortOrder) SELECT CategoryId, SortOrder FROM dbo.Categories WHERE IsFeatured = 1;

/* Commission: 5% default for member-owned rentals */
INSERT INTO dbo.CommissionRates (Rate, Scope, EffectiveFromUtc, Note, CreatedBy) VALUES (5.00, N'All', '2020-01-01', N'Default platform commission', N'System');

/* Notification templates. Placeholders use {{name}} syntax; output is plain text. */
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'account.verify_email', N'Email', N'Customer', N'Verify email', N'Confirm your email for {{site_name}}', N'Hi {{name}},

Confirm your email address to start renting:
{{link}}

The link expires in 48 hours. If you didn''t create an account, ignore this email.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'account.password_reset', N'Email', N'Customer', N'Password reset', N'Reset your {{site_name}} password', N'Hi {{name}},

Use this link to choose a new password:
{{link}}

It expires in 60 minutes. If you didn''t ask for this, you can ignore this email – your password stays the same.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'account.password_reset', N'Email', N'Admin', N'Staff password reset', N'Reset your {{site_name}} admin password', N'Hi {{name}},

Use this link to choose a new admin password:
{{link}}

It expires in 30 minutes. If you didn''t ask for this, tell your administrator.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'account.mobile_otp', N'SMS', N'Customer', N'Mobile verification code', N'', N'Your {{site_name}} code is {{code}}. It expires in 10 minutes. Never share it.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.confirmed', N'Email', N'Customer', N'Booking confirmed', N'Booking {{booking_ref}} confirmed', N'Hi {{name}},

Your booking {{booking_ref}} for {{item}} is confirmed.
Pickup: {{pickup}}
Return: {{return}}
Total paid: {{total}}

Pickup details are in your account: {{site_url}}/customer/bookings', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.confirmed', N'In-app', N'Customer', N'Booking confirmed', N'Booking {{booking_ref}} confirmed', N'{{item}} – pickup {{pickup}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.confirmed', N'SMS', N'Customer', N'Booking confirmed SMS', N'', N'{{site_name}}: booking {{booking_ref}} confirmed. Pickup {{pickup}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.requested', N'Email', N'Customer', N'Request sent to owner', N'Request {{booking_ref}} sent to the owner', N'Hi {{name}},

Your payment is held and your request for {{item}} has been sent to the owner. If they don''t accept it in time, you get a full refund automatically.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.requested', N'In-app', N'Customer', N'Request sent', N'Request {{booking_ref}} sent to the owner', N'Waiting for the owner to accept.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.request_received', N'Email', N'Member', N'New booking request', N'New request {{booking_ref}} for {{item}}', N'Hi {{name}},

You have a new booking request for {{item}}.
Pickup: {{pickup}}
Return: {{return}}

Accept or decline it here: {{site_url}}/member/bookings', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.request_received', N'In-app', N'Member', N'New booking request', N'New request {{booking_ref}}', N'{{item}} – {{pickup}} to {{return}}. Respond before it expires.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.new_for_owner', N'Email', N'Member', N'New booking', N'New booking {{booking_ref}} for {{item}}', N'Hi {{name}},

{{item}} has been booked.
Pickup: {{pickup}}
Return: {{return}}

Details: {{site_url}}/member/bookings', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.new_for_owner', N'In-app', N'Member', N'New booking', N'New booking {{booking_ref}}', N'{{item}} – {{pickup}} to {{return}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.new_rently', N'In-app', N'Admin', N'New Rently booking', N'New booking {{booking_ref}} for {{item}}', N'Pickup {{pickup}}. Prepare the item.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.rejected', N'Email', N'Customer', N'Request declined', N'Request {{booking_ref}} was declined', N'Hi {{name}},

The owner couldn''t accept your request for {{item}}: {{reason}}
A full refund is on its way.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.rejected', N'In-app', N'Customer', N'Request declined', N'Request {{booking_ref}} declined', N'Full refund on its way. Reason: {{reason}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.expired_refunded', N'In-app', N'Customer', N'Booking expired', N'Booking {{booking_ref}} couldn''t be confirmed', N'Any payment taken is being refunded in full.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.expired_refunded', N'Email', N'Customer', N'Booking expired', N'Booking {{booking_ref}} couldn''t be confirmed', N'Hi {{name}},

We couldn''t confirm booking {{booking_ref}}. Any payment taken is being refunded in full.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.ready', N'In-app', N'Customer', N'Ready for pickup', N'{{item}} is ready for pickup', N'Booking {{booking_ref}} – pickup {{pickup}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.cancelled', N'Email', N'Customer', N'Booking cancelled', N'Booking {{booking_ref}} cancelled', N'Hi {{name}},

Booking {{booking_ref}} for {{item}} has been cancelled ({{reason}}).
Refund including deposit: {{refund}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.cancelled', N'In-app', N'Customer', N'Booking cancelled', N'Booking {{booking_ref}} cancelled', N'Refund including deposit: {{refund}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.cancelled_owner', N'In-app', N'Member', N'Booking cancelled', N'Booking {{booking_ref}} was cancelled', N'{{item}} – {{reason}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.rescheduled', N'Email', N'Customer', N'Booking rescheduled', N'Booking {{booking_ref}} moved to {{pickup}}', N'Hi {{name}},

Your booking {{booking_ref}} for {{item}} has been moved.
New pickup: {{pickup}}
New return: {{return}}
No charge was made for this change.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.rescheduled', N'In-app', N'Customer', N'Booking rescheduled', N'Booking {{booking_ref}} rescheduled', N'{{item}} – new pickup {{pickup}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.rescheduled_owner', N'In-app', N'Member', N'Booking rescheduled', N'Booking {{booking_ref}} rescheduled', N'{{item}} – new pickup {{pickup}}, return {{return}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.owner_noshow', N'Email', N'Customer', N'Owner did not show up', N'Booking {{booking_ref}}: full refund on its way', N'Hi {{name}},

The owner did not hand over {{item}} for booking {{booking_ref}}, so the rental has been cancelled.
You are being refunded in full, including your deposit: {{refund}}.
We are sorry for the inconvenience.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.owner_noshow', N'In-app', N'Customer', N'Owner did not show up', N'Booking {{booking_ref}} cancelled – full refund', N'{{item}} was not handed over. Full refund including deposit: {{refund}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.noshow_owner', N'In-app', N'Member', N'No-show recorded', N'No-show recorded for {{booking_ref}}', N'{{item}} was not handed over. The renter has been refunded in full. {{reason}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.returned', N'In-app', N'Customer', N'Return confirmed', N'Return of {{item}} confirmed', N'Booking {{booking_ref}}. Your deposit is released after the claim window.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.overdue', N'In-app', N'Customer', N'Rental overdue', N'{{item}} is overdue', N'Please return it now. Late fees apply.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.overdue', N'SMS', N'Customer', N'Rental overdue SMS', N'', N'{{site_name}}: {{item}} ({{booking_ref}}) is overdue. Please return it now – late fees apply.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.overdue_owner', N'In-app', N'Member', N'Rental overdue', N'{{item}} hasn''t been returned', N'Booking {{booking_ref}} is overdue. We''ve reminded the renter.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'booking.overdue_admin', N'In-app', N'Admin', N'Rental overdue', N'Overdue: {{booking_ref}}', N'{{item}} has not been returned.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'extension.requested', N'In-app', N'Member', N'Extension requested', N'Extension requested on {{booking_ref}}', N'New return {{new_return}}. Accept or decline.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'extension.approved', N'In-app', N'Customer', N'Extension approved', N'Extension approved – pay {{amount}}', N'Pay to confirm the new return time on {{booking_ref}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'extension.rejected', N'In-app', N'Customer', N'Extension declined', N'Extension declined on {{booking_ref}}', N'{{reason}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'extension.paid', N'In-app', N'Member', N'Extension paid', N'Extension confirmed on {{booking_ref}}', N'New return {{new_return}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'deposit.released', N'In-app', N'Customer', N'Deposit settled', N'Deposit settled for {{booking_ref}}', N'Released {{released}}, deducted {{deducted}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'refund.completed', N'In-app', N'Customer', N'Refund completed', N'Your {{kind}} of {{amount}} has been sent', N'Booking {{booking_ref}}. Banks can take a few days to show it.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'refund.completed', N'Email', N'Customer', N'Refund completed', N'Your {{kind}} of {{amount}} has been sent', N'Hi {{name}},

We''ve sent your {{kind}} of {{amount}} for booking {{booking_ref}}. Banks can take a few working days to show it.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'payment.failed', N'In-app', N'Admin', N'Payment failed', N'A checkout payment failed', N'Session {{session}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'payout.requested', N'In-app', N'Admin', N'Payout requested', N'Payout {{payout_ref}} requested', N'Amount {{amount}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'payout.completed', N'In-app', N'Member', N'Payout completed', N'Payout {{payout_ref}} sent', N'{{amount}} – bank reference {{reference}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'payout.completed', N'Email', N'Member', N'Payout completed', N'Payout {{payout_ref}} sent', N'Hi {{name}},

We''ve sent {{amount}} to your bank account. Reference: {{reference}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'payout.failed', N'In-app', N'Member', N'Payout not completed', N'Payout {{payout_ref}} {{status}}', N'{{reason}} The amount is back in your available balance.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'payout.updated', N'In-app', N'Member', N'Payout updated', N'Payout {{payout_ref}} is {{status}}', N'', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'dispute.opened', N'In-app', N'Admin', N'New claim', N'New claim {{dispute_ref}} on {{booking_ref}}', N'{{type}} – {{item}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'dispute.opened_against', N'In-app', N'Customer', N'Claim opened', N'A claim was opened on {{booking_ref}}', N'{{type}}. Add your side of the story and evidence.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'dispute.opened_against', N'In-app', N'Member', N'Claim opened', N'A claim was opened on {{booking_ref}}', N'{{type}}. Add your side of the story and evidence.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'dispute.resolved', N'In-app', N'Customer', N'Claim decided', N'Claim {{dispute_ref}} decided', N'{{decision}}: {{reason}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'dispute.resolved', N'In-app', N'Member', N'Claim decided', N'Claim {{dispute_ref}} decided', N'{{decision}}: {{reason}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'reminder.pickup', N'In-app', N'Customer', N'Pickup reminder', N'Pickup soon: {{item}}', N'{{pickup}} – booking {{booking_ref}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'reminder.pickup', N'SMS', N'Customer', N'Pickup reminder SMS', N'', N'{{site_name}}: pickup of {{item}} at {{pickup}} ({{booking_ref}}).', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'reminder.pickup_owner', N'In-app', N'Member', N'Pickup reminder', N'Handover soon: {{item}}', N'{{pickup}} – booking {{booking_ref}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'reminder.return', N'In-app', N'Customer', N'Return reminder', N'Return due: {{item}}', N'{{return}} – booking {{booking_ref}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'reminder.return', N'SMS', N'Customer', N'Return reminder SMS', N'', N'{{site_name}}: please return {{item}} by {{return}} ({{booking_ref}}).', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'member.application_received', N'In-app', N'Admin', N'Member application', N'New member application', N'{{applicant}} applied to list items.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'member.approved', N'In-app', N'Customer', N'Member approved', N'You''re now a Rently member', N'Start listing items from your member portal.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'member.approved', N'Email', N'Customer', N'Member approved', N'Welcome to {{site_name}} members', N'Hi {{name}},

Your application is approved. Start listing: {{site_url}}/member', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'member.rejected', N'In-app', N'Customer', N'Member application declined', N'Your member application was declined', N'{{reason}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'member.info_requested', N'In-app', N'Customer', N'More information needed', N'We need more information for your member application', N'{{reason}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'listing.submitted', N'In-app', N'Admin', N'Listing submitted', N'Listing waiting for approval', N'{{item}} by {{member}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'listing.approved', N'In-app', N'Member', N'Listing approved', N'{{item}} is live', N'Your listing is now published.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'listing.rejected', N'In-app', N'Member', N'Listing needs changes', N'{{item}} was not approved', N'{{reason}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'listing.status_changed', N'In-app', N'Member', N'Listing hidden or suspended', N'{{item}} is now {{status}}', N'Rently changed the status of your listing. Reason: {{reason}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'message.new', N'In-app', N'Customer', N'New message', N'New message from {{from}}', N'{{preview}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'message.new', N'In-app', N'Member', N'New message', N'New message from {{from}}', N'{{preview}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'review.received', N'In-app', N'Member', N'New review', N'New {{rating}}-star review', N'{{headline}}', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'document.verified', N'In-app', N'Customer', N'ID verified', N'Your ID has been verified', N'You can now book items.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'document.rejected', N'In-app', N'Customer', N'ID not accepted', N'Your ID document wasn''t accepted', N'{{reason}} Please upload a new one.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'account.status_changed', N'In-app', N'Customer', N'Account status', N'Your account is now {{status}}', N'{{reason}}', N'System');

INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'case.opened', N'In-app', N'Admin', N'Support case opened', N'New {{type}} on {{booking_ref}}', N'Case {{case_ref}} – urgency {{urgency}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'contact.received', N'In-app', N'Admin', N'Contact message', N'New contact message', N'{{name}} wrote about {{topic}}.', N'System');
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy) VALUES (N'account.bank_changed', N'Email', N'Member', N'Payout bank account changed', N'Your {{site_name}} payout account was changed', N'Hi {{name}},

The bank account for your payouts was changed to an IBAN ending {{last4}}. For your security, payouts are paused for a few days.

If you didn''t make this change, contact us immediately at {{support_email}}.', N'System');

/* Website pages (editable in Admin > Website content) */
INSERT INTO dbo.WebsitePages (Slug, Title, Intro, Body, MetaTitle, MetaDescription, Status, IsSystem, FooterColumn, UpdatedBy) VALUES (N'about', N'About Rently', N'Rently is the UAE''s rental marketplace for everyday things.', N'<p>Rently connects people who need something for a day, a week or a month with verified members who own it – and with Rently''s own inventory, stored and maintained at our locations.</p><h2>Why renting</h2><p>Most cameras, tools, tents and party kits are used a handful of times a year. Renting saves money, storage space and waste.</p><h2>How we keep it safe</h2><ul><li>Every member is verified with an Emirates ID or passport before listing.</li><li>Renters verify their ID before their first booking.</li><li>Payments and refundable deposits are handled by Rently, not paid in cash.</li><li>Pickup and return are confirmed in the app by both sides, with condition notes.</li></ul>', N'About Rently | Rently', N'Rently is the UAE''s rental marketplace for everyday things.', N'Published', 1, N'Help', N'System');
INSERT INTO dbo.WebsitePages (Slug, Title, Intro, Body, MetaTitle, MetaDescription, Status, IsSystem, FooterColumn, UpdatedBy) VALUES (N'how-it-works', N'How it works', N'Rent in four steps, or earn by listing what you own.', N'<h2>For renters</h2><ol><li><strong>Find it.</strong> Search by category, emirate and dates.</li><li><strong>Book and pay.</strong> Your dates are held while you pay. The deposit is held separately and returned after the rental.</li><li><strong>Pick it up.</strong> Check the item and confirm pickup in your account.</li><li><strong>Return it.</strong> The owner confirms the return and your deposit is released after the claim window.</li></ol><h2>For members</h2><ol><li>Apply to become a member and verify your ID.</li><li>List items with photos, prices and pickup times.</li><li>Accept bookings, hand over and receive items back.</li><li>Request a payout of your available earnings to your UAE bank account. Rently keeps a commission on each rental.</li></ol>', N'How it works | Rently', N'Rent in four steps, or earn by listing what you own.', N'Published', 1, N'Earn', N'System');
INSERT INTO dbo.WebsitePages (Slug, Title, Intro, Body, MetaTitle, MetaDescription, Status, IsSystem, FooterColumn, UpdatedBy) VALUES (N'terms', N'Terms and conditions', N'The agreement between you and Rently.', N'<h2>1. Who we are</h2><p>Rently operates an online marketplace where members and Rently rent items to customers in the United Arab Emirates.</p><h2>2. Accounts</h2><p>You must be 18 or older and give accurate information. You are responsible for activity on your account.</p><h2>3. Bookings</h2><p>A booking is confirmed when payment succeeds and, where required, the owner accepts. Prices, fees, VAT and deposits are shown before you pay.</p><h2>4. Deposits</h2><p>Deposits are held by Rently and returned after the item is returned, minus any deductions approved under the claims process.</p><h2>5. Cancellations and refunds</h2><p>See the cancellation and refund policies. Owners and Rently can cancel in exceptional cases, in which case you receive a full refund.</p><h2>6. Care of items</h2><p>Use items as intended, return them on time, clean and complete. Late fees apply after the grace period.</p><h2>7. Liability</h2><p>Rently is not liable for indirect losses. Nothing in these terms limits rights you have under UAE law.</p><h2>8. Governing law</h2><p>These terms are governed by the laws of the United Arab Emirates.</p>', N'Terms and conditions | Rently', N'The agreement between you and Rently.', N'Published', 1, N'Policies', N'System');
INSERT INTO dbo.WebsitePages (Slug, Title, Intro, Body, MetaTitle, MetaDescription, Status, IsSystem, FooterColumn, UpdatedBy) VALUES (N'privacy', N'Privacy policy', N'How we collect and use your personal data.', N'<h2>What we collect</h2><p>Your name, contact details, identity documents you upload, booking and payment records, messages sent through Rently and technical data such as IP address.</p><h2>Why</h2><p>To run bookings, verify identity, prevent fraud, process payments, payouts and refunds, provide support and meet legal obligations.</p><h2>Sharing</h2><p>We share the minimum needed with the other party to a booking (for example the pickup location after confirmation), payment providers and authorities where required by law. We do not sell personal data.</p><h2>Security</h2><p>Identity documents are stored privately and only visible to authorised staff. Card details are handled by our payment provider and never stored by Rently.</p><h2>Your rights</h2><p>You can access, correct or ask us to delete your data, subject to records we must keep. Contact us using the details on the contact page.</p>', N'Privacy policy | Rently', N'How we collect and use your personal data.', N'Published', 1, N'Policies', N'System');
INSERT INTO dbo.WebsitePages (Slug, Title, Intro, Body, MetaTitle, MetaDescription, Status, IsSystem, FooterColumn, UpdatedBy) VALUES (N'rental-policy', N'Rental policy', N'Rules for every rental on Rently.', N'<ul><li>Pick up and return within the times shown on the booking.</li><li>Check the item at pickup and note any existing damage in the app.</li><li>Don''t lend or sub-rent items.</li><li>Return items clean and with all accessories.</li><li>Report problems through your booking as soon as they happen.</li></ul>', N'Rental policy | Rently', N'Rules for every rental on Rently.', N'Published', 1, N'Policies', N'System');
INSERT INTO dbo.WebsitePages (Slug, Title, Intro, Body, MetaTitle, MetaDescription, Status, IsSystem, FooterColumn, UpdatedBy) VALUES (N'cancellation-policy', N'Cancellation policy', N'When you can cancel and what you get back.', N'<p>Cancel from your booking page. The refund is calculated automatically from the rules in force when you booked:</p><ul><li>Cancel well before pickup: full refund of the rental and fees.</li><li>Cancel closer to pickup: a partial refund of the rental.</li><li>After the pickup time: no refund.</li></ul><p>Your security deposit is always returned in full when a booking is cancelled. If the owner or Rently cancels, you receive a full refund.</p>', N'Cancellation policy | Rently', N'When you can cancel and what you get back.', N'Published', 1, N'Policies', N'System');
INSERT INTO dbo.WebsitePages (Slug, Title, Intro, Body, MetaTitle, MetaDescription, Status, IsSystem, FooterColumn, UpdatedBy) VALUES (N'refund-policy', N'Refund policy', N'How cancellations, refunds and deposit returns work.', N'<h3>How refunds work</h3><p>Refunds are returned to the original payment method. Once approved, most refunds are issued within 1&ndash;2 business days; your bank may take a few more working days to show the money.</p><h3>Cancellations and rental refunds</h3><table><thead><tr><th>When you cancel</th><th>Rental refund</th><th>Refundable deposit</th></tr></thead><tbody><tr><td>48 hours or more before pickup</td><td>Full refund (100%)</td><td>Returned in full</td></tr><tr><td>Less than 48 hours before pickup</td><td>Half of the rental (50%)</td><td>Returned in full</td></tr><tr><td>After the pickup time</td><td>No refund</td><td>Returned after the rental, less any approved claims</td></tr><tr><td>Owner cancels, or the item is unavailable</td><td>Full refund (100%)</td><td>Returned in full</td></tr></tbody></table><p>The exact figures for your booking are always shown before you confirm a cancellation.</p><h3>Security deposit</h3><p>Your deposit is held separately from the rental and is not a charge. It is released after the item is returned and the claim window closes, minus any deductions approved through Rently&rsquo;s claims process.</p><h3>Damage or claims</h3><p>If a claim is opened, the deposit is held until Rently decides the claim. Both sides can add evidence, and the decision is explained to both. Any amount that is not deducted is released to you.</p>', N'Refund policy | Rently', N'How cancellations, refunds and deposit returns work.', N'Published', 1, N'Policies', N'System');
INSERT INTO dbo.WebsitePages (Slug, Title, Intro, Body, MetaTitle, MetaDescription, Status, IsSystem, FooterColumn, UpdatedBy) VALUES (N'member-listing-policy', N'Member listing policy', N'What you can list and how.', N'<ul><li>You must own the item and have the right to rent it out.</li><li>Photos must show the actual item. Describe any wear or faults.</li><li>Prohibited: weapons, hazardous materials, counterfeit goods, items requiring a licence you don''t hold, and anything illegal in the UAE.</li><li>Set a fair deposit that reflects the item''s value.</li><li>Keep your calendar up to date and respond to requests in time.</li></ul>', N'Member listing policy | Rently', N'What you can list and how.', N'Published', 1, N'Earn', N'System');
INSERT INTO dbo.WebsitePages (Slug, Title, Intro, Body, MetaTitle, MetaDescription, Status, IsSystem, FooterColumn, UpdatedBy) VALUES (N'help-centre', N'Help centre', N'Answers for renters and members.', N'<p>Browse the frequently asked questions below or contact us. For an issue with a booking, open the booking in your account and choose <strong>Report an issue</strong> so we have all the details.</p>', N'Help centre | Rently', N'Answers for renters and members.', N'Published', 1, N'Help', N'System');

/* Homepage sections */
INSERT INTO dbo.HomepageSections (SectionKey, Title, Subtitle, IsVisible, SortOrder) VALUES (N'hero', N'Rent it. Use it. Return it.', N'Cameras, tools, camping kits and party gear across the UAE – from verified members and from Rently.', 1, 1);
INSERT INTO dbo.HomepageSections (SectionKey, Title, Subtitle, IsVisible, SortOrder) VALUES (N'categories', N'Browse by category', N'', 1, 2);
INSERT INTO dbo.HomepageSections (SectionKey, Title, Subtitle, IsVisible, SortOrder) VALUES (N'featured', N'Featured rentals', N'Hand-picked by the Rently team.', 1, 3);
INSERT INTO dbo.HomepageSections (SectionKey, Title, Subtitle, IsVisible, SortOrder) VALUES (N'rently', N'Rently-owned items', N'Stored, cleaned and checked by Rently.', 1, 4);
INSERT INTO dbo.HomepageSections (SectionKey, Title, Subtitle, IsVisible, SortOrder) VALUES (N'how', N'How Rently works', N'', 1, 5);
INSERT INTO dbo.HomepageSections (SectionKey, Title, Subtitle, IsVisible, SortOrder) VALUES (N'members', N'Earn from what you own', N'Become a member and list items you don''t use every day.', 1, 6);
INSERT INTO dbo.HomepageSections (SectionKey, Title, Subtitle, IsVisible, SortOrder) VALUES (N'faq', N'Questions', N'', 1, 7);

/* FAQ */
INSERT INTO dbo.Faq (Category, Question, Answer, SortOrder, ShowOnHomepage) VALUES (N'Renting', N'How do I book an item?', N'Choose dates on the item page, check the price breakdown and pay. Your dates are held for a few minutes while you pay.', 1, 1);
INSERT INTO dbo.Faq (Category, Question, Answer, SortOrder, ShowOnHomepage) VALUES (N'Renting', N'What documents do I need?', N'An Emirates ID (front and back) or a passport with a valid UAE visa, plus a selfie. Vehicles also need a valid UAE driving licence. Staff verify documents before your first booking.', 2, 1);
INSERT INTO dbo.Faq (Category, Question, Answer, SortOrder, ShowOnHomepage) VALUES (N'Renting', N'How does the security deposit work?', N'The deposit is held separately from the rental price. After you return the item it is released automatically once the claim window ends, unless the owner opens a claim.', 3, 1);
INSERT INTO dbo.Faq (Category, Question, Answer, SortOrder, ShowOnHomepage) VALUES (N'Renting', N'What if I return late?', N'There is a short grace period, then an hourly late fee up to a daily cap. The fee is taken from the deposit.', 4, 0);
INSERT INTO dbo.Faq (Category, Question, Answer, SortOrder, ShowOnHomepage) VALUES (N'Payments', N'Which payment methods do you accept?', N'Cards through our payment provider''s secure checkout. Rently never sees or stores your card number.', 5, 0);
INSERT INTO dbo.Faq (Category, Question, Answer, SortOrder, ShowOnHomepage) VALUES (N'Payments', N'When will I get my refund?', N'Refunds are sent as soon as the cancellation is processed. Banks usually take 5–10 working days to show them.', 6, 0);
INSERT INTO dbo.Faq (Category, Question, Answer, SortOrder, ShowOnHomepage) VALUES (N'Members', N'How do I become a member?', N'Apply from your account with your display name, pickup area, ID and IBAN. We review applications, usually within a day.', 7, 1);
INSERT INTO dbo.Faq (Category, Question, Answer, SortOrder, ShowOnHomepage) VALUES (N'Members', N'How much commission does Rently charge?', N'A percentage of the rental value of member-owned items, shown in your earnings before you accept. Deposits are never commissioned.', 8, 0);
INSERT INTO dbo.Faq (Category, Question, Answer, SortOrder, ShowOnHomepage) VALUES (N'Members', N'When can I withdraw my earnings?', N'Earnings become available after the item is returned and the claim window has passed. Request a payout to your UAE IBAN from the member portal.', 9, 0);
INSERT INTO dbo.Faq (Category, Question, Answer, SortOrder, ShowOnHomepage) VALUES (N'Safety', N'What if an item is damaged?', N'Open a claim from the booking with photos. Rently reviews evidence from both sides and decides how much of the deposit, if any, is deducted.', 10, 0);

/* Footer links */
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Rent', N'Browse rentals', N'/browse', 1);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Rent', N'All categories', N'/categories', 2);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Earn', N'Become a member', N'/become-a-member', 1);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Earn', N'Member listing policy', N'/p/member-listing-policy', 2);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Earn', N'How it works', N'/p/how-it-works', 3);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Help', N'Help centre', N'/help', 1);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Help', N'Contact us', N'/contact', 2);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Help', N'About us', N'/p/about', 3);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Policies', N'Terms and conditions', N'/p/terms', 1);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Policies', N'Privacy policy', N'/p/privacy', 2);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Policies', N'Rental policy', N'/p/rental-policy', 3);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Policies', N'Cancellation policy', N'/p/cancellation-policy', 4);
INSERT INTO dbo.FooterLinks (ColumnName, Label, Url, SortOrder) VALUES (N'Policies', N'Refund policy', N'/p/refund-policy', 5);

COMMIT TRANSACTION;
PRINT 'Rently reference data loaded.';
