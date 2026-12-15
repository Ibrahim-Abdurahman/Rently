namespace Rently.Infrastructure;

public enum FieldType { Text, TextArea, Int, Decimal, Bool, Select, Email, Url, Color, Secret, Multi }

public sealed record SettingField(string Key, string Label, FieldType Type, string Default = "", string Help = "",
    string[]? Options = null, decimal? Min = null, decimal? Max = null, string? Suffix = null, bool Required = false, int MaxLength = 500);

public sealed record SettingSection(string Title, string Description, SettingField[] Fields);

public sealed record SettingPage(string Key, string Group, string Title, string Icon, string Subtitle, SettingSection[] Sections, string? Custom = null);

/// <summary>
/// Single source of truth for configurable settings. Each key listed here is read by application code
/// (see <see cref="Services.SettingKeys"/>); there are no decorative settings.
/// Missing keys are inserted with their defaults at start-up.
/// </summary>
public static class SettingsCatalog
{
    /// <summary>Options for selects whose choices live in the database (platform currency, operating country). Set once by <see cref="Services.CurrencyService"/>.</summary>
    public static Func<string, string[]?>? DynamicOptions { get; set; }
    public static string[] OptionsFor(SettingField f) => DynamicOptions?.Invoke(f.Key) ?? f.Options ?? Array.Empty<string>();

    public static readonly string[] Emirates = { "Abu Dhabi", "Dubai", "Sharjah", "Ajman", "Umm Al Quwain", "Ras Al Khaimah", "Fujairah" };

    public static readonly SettingPage[] Pages =
    {
        new("general", "Marketplace", "General", "gear", "Website identity, regional formats and maintenance mode.", new[]
        {
            new SettingSection("Website", "", new[]
            {
                new SettingField("site.name", "Website name", FieldType.Text, "Rently", Required: true, MaxLength: 60),
                new SettingField("site.tagline", "Tagline", FieldType.Text, "UAE's Rental Marketplace", MaxLength: 100),
                new SettingField("site.description", "Website description", FieldType.TextArea, "Rent cameras, tools, camping gear, event equipment and more from verified members and Rently across the UAE.", "Used as the default meta description.", MaxLength: 300),
            }),
            new SettingSection("Region and format", "", new[]
            {
                new SettingField("currency.code", "Platform currency", FieldType.Select, "AED", "The currency the platform runs in: listing prices, the ledger, commission, payouts and reports are kept in it. Customers in other countries see and pay in their own currency, converted at the rates under Currencies. Set it before adding listings or taking bookings: amounts already stored keep their numbers and are read in the new currency.", new[] { "AED" }),
                new SettingField("pricing.operatingCountry", "Operating country", FieldType.Select, "United Arab Emirates", "Where the business operates. Its tax rate and currency apply to visitors who haven't chosen a country yet. Add countries and set each one's tax rate under Countries & tax.", new[] { "United Arab Emirates" }),
                new SettingField("region.timezone", "Time zone", FieldType.Select, "Asia/Dubai", "All times are stored in UTC and shown in this time zone. It follows the operating country automatically unless you pick another zone here.", CountryProfiles.TimeZones),
                new SettingField("region.dateFormat", "Date format", FieldType.Select, "dd MMM yyyy", "", new[] { "dd MMM yyyy", "dd/MM/yyyy", "yyyy-MM-dd" }),
                new SettingField("region.timeFormat", "Time format", FieldType.Select, "HH:mm", "", new[] { "HH:mm", "h:mm tt" }),
            }),
            new SettingSection("Maintenance mode", "Visitors see a maintenance page. The admin area keeps working.", new[]
            {
                new SettingField("maintenance.enabled", "Maintenance mode", FieldType.Bool, "false"),
                new SettingField("maintenance.message", "Maintenance message", FieldType.TextArea, "We're upgrading Rently and will be back shortly.", MaxLength: 300),
            }),
        }),
        new("branding", "Marketplace", "Branding", "palette", "Company details printed on receipts and shown in the footer and emails.", new[]
        {
            new SettingSection("Company", "", new[]
            {
                new SettingField("brand.legalName", "Legal name", FieldType.Text, "Rently FZ-LLC", Required: true, MaxLength: 120),
                new SettingField("brand.tradeLicence", "Trade licence number", FieldType.Text, "", MaxLength: 40),
                new SettingField("brand.trn", "Tax registration number (TRN)", FieldType.Text, "", "Printed on tax invoices.", MaxLength: 20),
                new SettingField("brand.address", "Registered address", FieldType.Text, "Dubai, United Arab Emirates", MaxLength: 200),
                new SettingField("brand.supportEmail", "Support email", FieldType.Email, "hello@rently.ae", Required: true, MaxLength: 256),
                new SettingField("brand.supportPhone", "Support phone", FieldType.Text, "800 RENTLY", MaxLength: 30),
            }),
            new SettingSection("Look", "The logo, colours and fonts are on the Theme & branding page.", new[]
            {
                new SettingField("brand.emailFooter", "Email footer", FieldType.TextArea, "Rently FZ-LLC · Dubai, United Arab Emirates", MaxLength: 300),
            }),
        }),
        new("branding-theme", "Marketplace", "Theme & branding", "brush", "Upload your logo and set the colours and fonts for the whole website.", new[]
        {
            new SettingSection("Theme", "", new[]
            {
                new SettingField("brand.customTheme", "Use these colours across the site", FieldType.Bool, "false", "When off, the default Rently theme is used."),
                new SettingField("brand.primaryColor", "Primary colour", FieldType.Color, "#0B4A3F", "Buttons, links and highlights."),
                new SettingField("brand.primaryDark", "Primary (dark) colour", FieldType.Color, "#083A31", "Hover and pressed states."),
                new SettingField("brand.accentColor", "Accent colour", FieldType.Color, "#D9A21B", "Secondary highlights and the Rently badge."),
                new SettingField("brand.fontStyle", "Font style", FieldType.Select, "Default", "", new[] { "Default", "Modern", "Classic", "Rounded" }),
            }),
            new SettingSection("Logos and images", "", new[]
            {
                new SettingField("brand.logoFileId", "Logo", FieldType.Text, "", MaxLength: 40),
                new SettingField("brand.logoDarkFileId", "Logo (dark backgrounds)", FieldType.Text, "", MaxLength: 40),
                new SettingField("brand.faviconFileId", "Favicon", FieldType.Text, "", MaxLength: 40),
                new SettingField("brand.ogImageFileId", "Social share image", FieldType.Text, "", MaxLength: 40),
            }),
        }, Custom: "theme"),
        new("registration", "Accounts", "Registration", "person-plus", "Who can sign up and the password rules.", new[]
        {
            new SettingSection("Registration", "", new[]
            {
                new SettingField("reg.enabled", "Enable registration", FieldType.Bool, "true", "Turn off to stop all new sign-ups."),
                new SettingField("reg.requireEmailVerification", "Email verification required before booking", FieldType.Bool, "true"),
                new SettingField("reg.requireMobileVerification", "Mobile verification required before booking", FieldType.Bool, "false", "Needs SMS to be configured."),
                new SettingField("reg.requireIdForBooking", "Verified ID required before booking", FieldType.Bool, "true", "Renter must have a national ID or passport approved by staff."),
            }),
            new SettingSection("Password rules", "Applied to customers, members and staff.", new[]
            {
                new SettingField("pw.minLength", "Minimum length", FieldType.Int, "10", Min: 8, Max: 64, Suffix: "characters"),
                new SettingField("pw.upperLower", "Require upper and lower case", FieldType.Bool, "true"),
                new SettingField("pw.number", "Require a number", FieldType.Bool, "true"),
                new SettingField("pw.symbol", "Require a symbol", FieldType.Bool, "false"),
                new SettingField("pw.blockCommon", "Block common passwords", FieldType.Bool, "true"),
            }),
        }),
        new("members", "Accounts", "Members", "person-badge", "Rules for getting listing privileges.", new[]
        {
            new SettingSection("Member applications", "", new[]
            {
                new SettingField("member.applicationsEnabled", "Accept member applications", FieldType.Bool, "true"),
                new SettingField("member.requireVerifiedId", "Require a verified ID document before approval", FieldType.Bool, "true"),
                new SettingField("member.approvalSlaHours", "Approval target", FieldType.Int, "24", "Applications older than this are flagged as overdue.", Min: 1, Max: 720, Suffix: "hours"),
                new SettingField("member.ownerReviews", "Allow members to review renters", FieldType.Bool, "true"),
            }),
        }),
        new("security", "Accounts", "Security", "shield-lock", "Sessions, log-in protection and uploads.", new[]
        {
            new SettingSection("Sessions", "", new[]
            {
                new SettingField("session.customerIdleMinutes", "Customer and member idle timeout", FieldType.Int, "120", Min: 5, Max: 1440, Suffix: "minutes"),
                new SettingField("session.adminIdleMinutes", "Admin idle timeout", FieldType.Int, "30", Min: 5, Max: 480, Suffix: "minutes"),
                new SettingField("session.customerAbsoluteHours", "Customer maximum session length", FieldType.Int, "168", Min: 1, Max: 720, Suffix: "hours"),
                new SettingField("session.adminAbsoluteHours", "Admin maximum session length", FieldType.Int, "12", Min: 1, Max: 24, Suffix: "hours"),
            }),
            new SettingSection("Log-in protection", "", new[]
            {
                new SettingField("login.maxAttempts", "Failed attempts before lockout", FieldType.Int, "5", Min: 3, Max: 20),
                new SettingField("login.lockoutMinutes", "Lockout duration", FieldType.Int, "15", Min: 1, Max: 1440, Suffix: "minutes"),
                new SettingField("staff.passwordExpiryDays", "Staff password expiry", FieldType.Int, "90", "0 = never.", Min: 0, Max: 365, Suffix: "days"),
                new SettingField("staff.ipAllowList", "Admin IP allow-list", FieldType.TextArea, "", "One IP address per line. Leave empty to allow all. Make sure your own IP is listed before saving.", MaxLength: 2000),
            }),
            new SettingSection("File uploads", "JPEG, PNG, WEBP and PDF only; file signatures are checked and files are stored outside the web root.", new[]
            {
                new SettingField("upload.maxMb", "Maximum upload size", FieldType.Int, "8", Min: 1, Max: 20, Suffix: "MB"),
            }),
        }),
        new("listings", "Rentals", "Listings", "grid", "Approval and photo rules for listings.", new[]
        {
            new SettingSection("Approval", "", new[]
            {
                new SettingField("listing.requireApproval", "Require approval before publishing", FieldType.Bool, "true"),
                new SettingField("listing.reapproveOnEdit", "Send published listings back to review when photos, category or description change", FieldType.Bool, "true"),
            }),
            new SettingSection("Photos", "", new[]
            {
                new SettingField("listing.minImages", "Minimum photos", FieldType.Int, "3", Min: 1, Max: 10),
                new SettingField("listing.maxImages", "Maximum photos", FieldType.Int, "10", Min: 1, Max: 20),
            }),
        }),
        new("bookings", "Rentals", "Bookings", "calendar-check", "How bookings are confirmed and limited.", new[]
        {
            new SettingSection("Confirmation", "", new[]
            {
                new SettingField("booking.allowInstant", "Allow instant booking", FieldType.Bool, "true", "When off, every member-owned booking needs owner approval after payment."),
                new SettingField("booking.ownerResponseHours", "Owner response window", FieldType.Int, "12", "Unanswered requests are rejected and refunded automatically.", Min: 1, Max: 72, Suffix: "hours"),
                new SettingField("booking.reservationMinutes", "Checkout reservation timeout", FieldType.Int, "10", "Dates are held while the customer pays, then released.", Min: 5, Max: 60, Suffix: "minutes"),
            }),
            new SettingSection("Limits", "", new[]
            {
                new SettingField("booking.maxDays", "Maximum rental duration", FieldType.Int, "90", Min: 1, Max: 365, Suffix: "days"),
                new SettingField("booking.minNoticeHours", "Minimum notice (marketplace floor)", FieldType.Int, "2", Min: 0, Max: 168, Suffix: "hours"),
                new SettingField("booking.advanceDays", "Advance booking window", FieldType.Int, "180", Min: 7, Max: 730, Suffix: "days"),
            }),
        }),
        new("pricing", "Rentals", "Rental pricing", "tag", "Fees and VAT added at checkout.", new[]
        {
            new SettingSection("Fees", "", new[]
            {
                new SettingField("pricing.serviceFee", "Customer service fee", FieldType.Decimal, "15", "Charged to the renter on each booking. Platform revenue.", Min: 0, Max: 500, Suffix: "{cur} per booking"),
                new SettingField("pricing.vatRate", "VAT rate", FieldType.Decimal, "5", "Applied to rental, fees and service fee. Not applied to deposits.", Min: 0, Max: 30, Suffix: "%"),
                new SettingField("pricing.allowDiscounts", "Allow long-rental discounts on listings", FieldType.Bool, "true"),
                new SettingField("pricing.maxDiscount", "Maximum listing discount", FieldType.Decimal, "40", Min: 0, Max: 90, Suffix: "%"),
            }),
        }),
        new("deposits", "Rentals", "Security deposits", "shield-check", "Deposits are held liabilities, never revenue or commission.", new[]
        {
            new SettingSection("Deposits", "", new[]
            {
                new SettingField("deposit.min", "Minimum deposit", FieldType.Decimal, "0", Min: 0, Max: 50000, Suffix: "{cur}"),
                new SettingField("deposit.max", "Maximum deposit", FieldType.Decimal, "10000", Min: 0, Max: 100000, Suffix: "{cur}"),
                new SettingField("deposit.claimWindowHours", "Owner claim window after return", FieldType.Int, "48", "If no claim is opened, the deposit is released automatically.", Min: 0, Max: 336, Suffix: "hours"),
                new SettingField("deposit.autoRelease", "Release deposits automatically after the claim window", FieldType.Bool, "true"),
                new SettingField("dispute.decisionDays", "Dispute decision deadline", FieldType.Int, "3", Min: 1, Max: 30, Suffix: "days"),
            }),
        }),
        new("cancellation", "Rentals", "Cancellation and refunds", "arrow-counterclockwise", "Customer refund amounts are calculated from these rules.", new[]
        {
            new SettingSection("Customer cancellation", "", new[]
            {
                new SettingField("cancel.freeHours", "Full refund if cancelled at least", FieldType.Int, "48", Min: 0, Max: 720, Suffix: "hours before pickup"),
                new SettingField("cancel.partialPercent", "Refund of rental when cancelled later (before pickup)", FieldType.Decimal, "50", Min: 0, Max: 100, Suffix: "%"),
                new SettingField("cancel.refundServiceFee", "Refund the service fee on full refunds", FieldType.Bool, "true"),
            }),
            new SettingSection("Member cancellation", "Renters always get 100% back when the owner cancels.", new[]
            {
                new SettingField("cancel.memberCutoffHours", "Members cannot cancel within", FieldType.Int, "24", Min: 0, Max: 168, Suffix: "hours of pickup"),
            }),
            new SettingSection("Refund processing", "", new[]
            {
                new SettingField("refund.processingText", "Refund time shown to customers", FieldType.Text, "5–10 working days, depending on your bank", MaxLength: 100),
                new SettingField("refund.approvalAbove", "Refunds above this need a second approver", FieldType.Decimal, "1000", Min: 0, Max: 100000, Suffix: "{cur}"),
            }),
        }),
        new("late-returns", "Rentals", "Late returns", "alarm", "Defaults for new listings, and how overdue rentals are handled.", new[]
        {
            new SettingSection("Late fees", "", new[]
            {
                new SettingField("late.enabled", "Charge late fees", FieldType.Bool, "true"),
                new SettingField("late.graceMinutes", "Default grace period", FieldType.Int, "60", Min: 0, Max: 600, Suffix: "minutes"),
                new SettingField("late.hourlyFee", "Default hourly late fee", FieldType.Decimal, "20", Min: 0, Max: 1000, Suffix: "{cur}"),
                new SettingField("late.dailyMax", "Default daily cap", FieldType.Decimal, "150", Min: 0, Max: 10000, Suffix: "{cur}"),
                new SettingField("late.escalateHours", "Open a support case when overdue by", FieldType.Int, "24", Min: 1, Max: 336, Suffix: "hours"),
            }),
        }),
        new("locations", "Rentals", "Locations and privacy", "geo-alt", "Service area and what renters can see before booking.", new[]
        {
            new SettingSection("Service area", "The regions served (emirates, states, governorates…) are managed on the Locations → Regions page.", new[]
            {
                new SettingField("locations.hideExactAddress", "Hide exact pickup address until the booking is confirmed", FieldType.Bool, "true"),
            }),
        }),
        new("payment-gateway", "Money", "Payment gateway", "credit-card", "Stripe Checkout. Keys are encrypted and never shown again in full.", new[]
        {
            new SettingSection("Mode", "", new[]
            {
                new SettingField("payment.mode", "Payment mode", FieldType.Select, "Sandbox", "Sandbox simulates payments without contacting Stripe and is clearly labelled to customers. Use Test with Stripe test keys before going Live.", new[] { "Sandbox", "Test", "Live" }),
            }),
            new SettingSection("Stripe credentials", "Find these in the Stripe dashboard under Developers.", new[]
            {
                new SettingField("stripe.publishableKey", "Publishable key", FieldType.Text, "", "Starts with pk_test_ or pk_live_. Safe to expose in the browser.", MaxLength: 200),
                new SettingField("stripe.secretKey", "Secret key", FieldType.Secret, "", "Starts with sk_test_ or sk_live_.", MaxLength: 200),
                new SettingField("stripe.webhookSecret", "Webhook signing secret", FieldType.Secret, "", "Starts with whsec_. Webhook URL: /payments/webhook/stripe", MaxLength: 200),
            }),
        }),
        new("payouts", "Money", "Member payouts", "bank", "When members can withdraw earnings.", new[]
        {
            new SettingSection("Payouts", "", new[]
            {
                new SettingField("payout.min", "Minimum payout", FieldType.Decimal, "100", Min: 0, Max: 100000, Suffix: "{cur}"),
                new SettingField("payout.max", "Maximum per request", FieldType.Decimal, "20000", Min: 1, Max: 1000000, Suffix: "{cur}"),
                new SettingField("payout.holdDaysAfterIbanChange", "Hold payouts after IBAN change", FieldType.Int, "7", Min: 0, Max: 60, Suffix: "days"),
                new SettingField("earning.availableAfterHours", "Earnings become available after return", FieldType.Int, "48", "Usually equal to the deposit claim window.", Min: 0, Max: 720, Suffix: "hours"),
            }),
        }),
        new("email", "Communication", "Email", "envelope", "SMTP server used for all outgoing email.", new[]
        {
            new SettingSection("SMTP", "", new[]
            {
                new SettingField("smtp.enabled", "Send email", FieldType.Bool, "false", "When off, emails are logged as Skipped."),
                new SettingField("smtp.host", "SMTP host", FieldType.Text, "", MaxLength: 200),
                new SettingField("smtp.port", "SMTP port", FieldType.Int, "587", Min: 1, Max: 65535),
                new SettingField("smtp.ssl", "Use TLS", FieldType.Bool, "true"),
                new SettingField("smtp.username", "SMTP username", FieldType.Text, "", MaxLength: 200),
                new SettingField("smtp.password", "SMTP password", FieldType.Secret, "", MaxLength: 200),
                new SettingField("smtp.fromName", "Sender name", FieldType.Text, "Rently", MaxLength: 100),
                new SettingField("smtp.fromEmail", "Sender email", FieldType.Email, "no-reply@rently.ae", MaxLength: 256),
            }),
        }),
        new("sms", "Communication", "SMS", "phone", "Generic HTTP SMS gateway (JSON POST).", new[]
        {
            new SettingSection("Provider", "Rently sends POST {endpoint} with JSON {\"to\",\"from\",\"text\"} and header Authorization: Bearer {API key}.", new[]
            {
                new SettingField("sms.enabled", "Send SMS", FieldType.Bool, "false"),
                new SettingField("sms.endpoint", "API endpoint (HTTPS)", FieldType.Url, "", MaxLength: 300),
                new SettingField("sms.apiKey", "API key", FieldType.Secret, "", MaxLength: 300),
                new SettingField("sms.senderId", "Sender ID", FieldType.Text, "RENTLY", MaxLength: 11),
                new SettingField("sms.dailyLimit", "Daily sending limit", FieldType.Int, "2000", Min: 0, Max: 1000000),
            }),
        }),
        new("integrations", "Communication", "Integrations", "plug", "Optional third-party services. All are off until you add keys; the site works without them.", new[]
        {
            new SettingSection("WhatsApp (Cloud API)", "Send booking updates over WhatsApp. Rently POSTs the Cloud API message endpoint with a Bearer token. Leave off to use email and SMS only.", new[]
            {
                new SettingField("whatsapp.enabled", "Send WhatsApp messages", FieldType.Bool, "false"),
                new SettingField("whatsapp.endpoint", "Messages endpoint (HTTPS)", FieldType.Url, "", "e.g. https://graph.facebook.com/v21.0/{phone-number-id}/messages", MaxLength: 300),
                new SettingField("whatsapp.token", "Access token", FieldType.Secret, "", "Permanent or system-user token.", MaxLength: 400),
                new SettingField("whatsapp.from", "Sender display name", FieldType.Text, "Rently", MaxLength: 60),
            }),
            new SettingSection("Maps", "Shows a map on listing and pickup pages. Without a key, a static area outline is shown instead.", new[]
            {
                new SettingField("maps.provider", "Provider", FieldType.Select, "None", "", new[] { "None", "Google", "Mapbox" }),
                new SettingField("maps.apiKey", "API key", FieldType.Secret, "", "Browser key, restricted to your domain.", MaxLength: 300),
            }),
            new SettingSection("Human verification (reCAPTCHA v3)", "Protects registration and contact forms from bots. Without keys, forms submit normally.", new[]
            {
                new SettingField("recaptcha.enabled", "Enable reCAPTCHA", FieldType.Bool, "false"),
                new SettingField("recaptcha.siteKey", "Site key", FieldType.Text, "", "Shown in the browser.", MaxLength: 200),
                new SettingField("recaptcha.secret", "Secret key", FieldType.Secret, "", "Used server-side to verify.", MaxLength: 200),
            }),
            new SettingSection("Analytics", "Adds a tracking tag to public pages. Admin and account pages are never tracked.", new[]
            {
                new SettingField("analytics.provider", "Provider", FieldType.Select, "None", "", new[] { "None", "Google Analytics 4", "Plausible" }),
                new SettingField("analytics.id", "Measurement ID / domain", FieldType.Text, "", "e.g. G-XXXXXXX for GA4, or your site domain for Plausible.", MaxLength: 120),
            }),
        }),
        new("notifications", "Communication", "Notifications", "bell", "Reminders, quiet hours and messaging rules.", new[]
        {
            new SettingSection("Reminders", "", new[]
            {
                new SettingField("notify.pickupReminderHours", "Pickup reminder", FieldType.Int, "24", Min: 1, Max: 168, Suffix: "hours before"),
                new SettingField("notify.returnReminderHours", "Return reminder", FieldType.Int, "6", Min: 1, Max: 72, Suffix: "hours before"),
                new SettingField("notify.smsQuietStart", "SMS quiet hours start", FieldType.Int, "22", Min: 0, Max: 23, Suffix: ":00"),
                new SettingField("notify.smsQuietEnd", "SMS quiet hours end", FieldType.Int, "8", Min: 0, Max: 23, Suffix: ":00"),
                new SettingField("notify.adminEmails", "Admin alert recipients", FieldType.TextArea, "", "One email per line. Receives new disputes, failed payments and overdue rentals.", MaxLength: 1000),
            }),
            new SettingSection("Messaging", "", new[]
            {
                new SettingField("messages.blockContacts", "Hide phone numbers and emails in messages before a booking is confirmed", FieldType.Bool, "true"),
            }),
        }),
        new("seo", "Marketplace", "SEO", "search", "Search engine settings.", new[]
        {
            new SettingSection("Meta", "", new[]
            {
                new SettingField("seo.homeTitle", "Homepage title", FieldType.Text, "Rently — Rent anything in the UAE", MaxLength: 70),
                new SettingField("seo.sitemap", "Publish sitemap.xml", FieldType.Bool, "true"),
                new SettingField("seo.robots", "robots.txt", FieldType.TextArea, "User-agent: *\nDisallow: /admin\nDisallow: /customer\nDisallow: /member\nDisallow: /account\nDisallow: /checkout", MaxLength: 2000),
            }),
        }),
        new("commission", "Money", "Commission", "percent", "Default 5%. A change applies to new bookings only.", Array.Empty<SettingSection>(), Custom: "commission"),
        new("currencies", "Money", "Currencies", "currency-exchange", "Currencies customers can shop and pay in, with manual exchange rates against the platform currency. The ledger, payouts and reports stay in the platform currency.", Array.Empty<SettingSection>(), Custom: "currencies"),
        new("tax", "Money", "Countries & tax", "globe2", "Countries customers can shop from: each sets the currency they see and pay in and the tax rate applied at checkout. The operating country is the default.", Array.Empty<SettingSection>(), Custom: "tax"),
        new("account", "Accounts", "My admin account", "person-circle", "Your profile, password and sessions.", Array.Empty<SettingSection>(), Custom: "account"),
        new("backup", "System", "Backup", "database", "Database backups and history.", Array.Empty<SettingSection>(), Custom: "backup"),
        new("system", "System", "System information", "info-circle", "Version, health and storage.", Array.Empty<SettingSection>(), Custom: "system"),
    };

    public static IEnumerable<SettingField> AllFields() => Pages.SelectMany(p => p.Sections).SelectMany(s => s.Fields);
    public static SettingPage? Page(string key) => Pages.FirstOrDefault(p => p.Key == key);
    public static SettingField? Field(string key) => AllFields().FirstOrDefault(f => f.Key == key);
    public static string Category(string key) => Pages.FirstOrDefault(p => p.Sections.SelectMany(s => s.Fields).Any(f => f.Key == key))?.Key ?? "other";
}
