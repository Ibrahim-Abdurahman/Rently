/* Rently — indexes, append-only triggers and reporting views. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
CREATE INDEX IX_Users_Status ON dbo.Users (Status) INCLUDE (FullName, Email, IsMember) WHERE IsDeleted = 0;
CREATE INDEX IX_Users_Mobile ON dbo.Users (Mobile);
CREATE INDEX IX_Sessions_User ON dbo.UserSessions (UserId) WHERE RevokedUtc IS NULL;
CREATE INDEX IX_Sessions_Staff ON dbo.UserSessions (StaffId) WHERE RevokedUtc IS NULL;
CREATE INDEX IX_LoginAttempts_Email ON dbo.LoginAttempts (Email, CreatedUtc);
CREATE INDEX IX_Tokens_Hash ON dbo.UserTokens (TokenHash) INCLUDE (Purpose, ExpiresUtc, UsedUtc);
CREATE INDEX IX_UserDocuments_User ON dbo.UserDocuments (UserId) WHERE IsDeleted = 0;
CREATE INDEX IX_MemberApps_Status ON dbo.MemberApplications (Status, SubmittedUtc);
CREATE INDEX IX_MemberApps_User ON dbo.MemberApplications (UserId);
CREATE INDEX IX_Listings_Browse ON dbo.Listings (Status, CategoryId, Emirate) INCLUDE (Name, DailyPrice, Rating, OwnerType) WHERE IsDeleted = 0;
CREATE INDEX IX_Listings_Owner ON dbo.Listings (OwnerUserId) WHERE IsDeleted = 0;
CREATE INDEX IX_Listings_Location ON dbo.Listings (RentlyLocationId) WHERE IsDeleted = 0;
CREATE INDEX IX_ListingImages_Listing ON dbo.ListingImages (ListingId, SortOrder);
CREATE INDEX IX_Blocks_Listing ON dbo.AvailabilityBlocks (ListingId, StartUtc, EndUtc) INCLUDE (BlockType, ExpiresUtc, BookingId);
CREATE INDEX IX_Blocks_Expiry ON dbo.AvailabilityBlocks (ExpiresUtc) WHERE ExpiresUtc IS NOT NULL;
CREATE INDEX IX_Bookings_Renter ON dbo.Bookings (RenterUserId, Status);
CREATE INDEX IX_Bookings_Owner ON dbo.Bookings (OwnerUserId, Status);
CREATE INDEX IX_Bookings_Listing ON dbo.Bookings (ListingId, StartUtc);
CREATE INDEX IX_Bookings_Status ON dbo.Bookings (Status, EndUtc) INCLUDE (StartUtc, ReservationExpiresUtc);
CREATE INDEX IX_Bookings_Created ON dbo.Bookings (CreatedUtc);
CREATE INDEX IX_BookingHistory_Booking ON dbo.BookingStatusHistory (BookingId, CreatedUtc);
CREATE INDEX IX_Extensions_Booking ON dbo.BookingExtensions (BookingId);
CREATE INDEX IX_Payments_Booking ON dbo.Payments (BookingId);
CREATE INDEX IX_Payments_Session ON dbo.Payments (ProviderSessionId) WHERE ProviderSessionId IS NOT NULL;
CREATE INDEX IX_Payments_Created ON dbo.Payments (CreatedUtc, Status);
CREATE INDEX IX_Refunds_Booking ON dbo.Refunds (BookingId);
CREATE INDEX IX_Refunds_Status ON dbo.Refunds (Status);
CREATE INDEX IX_Deposits_Status ON dbo.SecurityDeposits (Status, ReleaseDueUtc);
CREATE INDEX IX_CommissionTx_Booking ON dbo.CommissionTransactions (BookingId);
CREATE INDEX IX_CommissionTx_Created ON dbo.CommissionTransactions (CreatedUtc);
CREATE INDEX IX_Earnings_Member ON dbo.MemberEarnings (MemberUserId, Status);
CREATE INDEX IX_Earnings_Available ON dbo.MemberEarnings (Status, AvailableFromUtc);
CREATE INDEX IX_Payouts_Member ON dbo.MemberPayouts (MemberUserId, Status);
CREATE INDEX IX_Disputes_Booking ON dbo.Disputes (BookingId);
CREATE INDEX IX_Disputes_Status ON dbo.Disputes (Status, DecisionDueUtc);
CREATE INDEX IX_Reviews_Listing ON dbo.Reviews (ListingId, Status);
CREATE INDEX IX_Reviews_Subject ON dbo.Reviews (SubjectUserId, Status);
CREATE INDEX IX_Conversations_Renter ON dbo.Conversations (RenterUserId, LastMessageUtc);
CREATE INDEX IX_Conversations_Owner ON dbo.Conversations (OwnerUserId, LastMessageUtc);
CREATE INDEX IX_Messages_Conversation ON dbo.Messages (ConversationId, CreatedUtc);
CREATE INDEX IX_Notifications_User ON dbo.Notifications (UserId, IsRead, CreatedUtc) WHERE IsDeleted = 0;
CREATE INDEX IX_Notifications_Staff ON dbo.Notifications (StaffId, IsRead, CreatedUtc) WHERE IsDeleted = 0;
CREATE INDEX IX_Delivery_Queue ON dbo.NotificationDeliveryLogs (Status, NextAttemptUtc);
CREATE INDEX IX_AuditLogs_Created ON dbo.AuditLogs (CreatedUtc);
CREATE INDEX IX_AuditLogs_Module ON dbo.AuditLogs (Module, CreatedUtc);
CREATE INDEX IX_AuditLogs_Actor ON dbo.AuditLogs (ActorType, ActorId);
CREATE INDEX IX_SecurityEvents_Created ON dbo.SecurityEvents (CreatedUtc);
CREATE INDEX IX_SupportCases_Status ON dbo.SupportCases (Kind, Status);
CREATE INDEX IX_SupportCases_Booking ON dbo.SupportCases (BookingId);
GO

/* Audit trail and financial ledgers are append-only. */
CREATE TRIGGER dbo.TR_AuditLogs_AppendOnly ON dbo.AuditLogs INSTEAD OF UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    THROW 51000, 'AuditLogs is append-only.', 1;
END;
GO
CREATE TRIGGER dbo.TR_CommissionTx_AppendOnly ON dbo.CommissionTransactions INSTEAD OF UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    THROW 51001, 'CommissionTransactions is append-only. Record an adjustment instead.', 1;
END;
GO
CREATE TRIGGER dbo.TR_DepositTx_AppendOnly ON dbo.DepositTransactions INSTEAD OF UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    THROW 51002, 'DepositTransactions is append-only.', 1;
END;
GO
CREATE TRIGGER dbo.TR_BookingHistory_AppendOnly ON dbo.BookingStatusHistory INSTEAD OF UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    THROW 51003, 'BookingStatusHistory is append-only.', 1;
END;
GO

CREATE VIEW dbo.EmailLogs AS SELECT * FROM dbo.NotificationDeliveryLogs WHERE Channel = N'Email';
GO
CREATE VIEW dbo.SMSLogs AS SELECT * FROM dbo.NotificationDeliveryLogs WHERE Channel = N'SMS';
GO
