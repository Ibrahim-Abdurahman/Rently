-- 007-reschedule.sql
-- Adds reschedule tracking to Bookings (F-11). Idempotent: safe to run more than once.
-- A booking may be rescheduled once, free, at least 24h before pickup; these columns record that.

IF COL_LENGTH('dbo.Bookings', 'RescheduleCount') IS NULL
BEGIN
    ALTER TABLE dbo.Bookings
        ADD RescheduleCount INT NOT NULL CONSTRAINT DF_Bookings_RescheduleCount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.Bookings', 'RescheduledUtc') IS NULL
BEGIN
    ALTER TABLE dbo.Bookings
        ADD RescheduledUtc DATETIME2 NULL;
END
GO

-- Notification templates for the new reschedule / owner-no-show events (F-11).
-- Guarded so re-running does not duplicate. In-app and email for the renter; in-app for the owner.
MERGE dbo.NotificationTemplates AS t
USING (VALUES
    (N'booking.rescheduled', N'Email', N'Customer', N'Booking rescheduled', N'Booking {{booking_ref}} moved to {{pickup}}', N'Hi {{name}},

Your booking {{booking_ref}} for {{item}} has been moved.
New pickup: {{pickup}}
New return: {{return}}
No charge was made for this change.'),
    (N'booking.rescheduled', N'In-app', N'Customer', N'Booking rescheduled', N'Booking {{booking_ref}} rescheduled', N'{{item}} – new pickup {{pickup}}.'),
    (N'booking.rescheduled_owner', N'In-app', N'Member', N'Booking rescheduled', N'Booking {{booking_ref}} rescheduled', N'{{item}} – new pickup {{pickup}}, return {{return}}.'),
    (N'booking.owner_noshow', N'Email', N'Customer', N'Owner did not show up', N'Booking {{booking_ref}}: full refund on its way', N'Hi {{name}},

The owner did not hand over {{item}} for booking {{booking_ref}}, so the rental has been cancelled.
You are being refunded in full, including your deposit: {{refund}}.
We are sorry for the inconvenience.'),
    (N'booking.owner_noshow', N'In-app', N'Customer', N'Owner did not show up', N'Booking {{booking_ref}} cancelled – full refund', N'{{item}} was not handed over. Full refund including deposit: {{refund}}.'),
    (N'booking.noshow_owner', N'In-app', N'Member', N'No-show recorded', N'No-show recorded for {{booking_ref}}', N'{{item}} was not handed over. The renter has been refunded in full. {{reason}}')
) AS s (EventKey, Channel, Audience, Name, Subject, Body)
    ON t.EventKey = s.EventKey AND t.Channel = s.Channel AND t.Audience = s.Audience AND t.Language = N'en'
WHEN NOT MATCHED THEN
    INSERT (EventKey, Channel, Audience, Name, Subject, Body, UpdatedBy)
    VALUES (s.EventKey, s.Channel, s.Audience, s.Name, s.Subject, s.Body, N'System');
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersions WHERE Version = 7) INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (7, N'Booking reschedule columns and no-show/reschedule notification templates');
GO
