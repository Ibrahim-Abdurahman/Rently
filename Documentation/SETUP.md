# Rently — local setup (Windows)

This gets Rently running on a developer PC with SQL Server. For production on IIS see `DEPLOYMENT-IIS.md`.

## 1. Requirements

| Component | Version |
|---|---|
| Windows 10/11 or Windows Server 2019+ | — |
| .NET SDK | 10.0.x (`dotnet --version` must start with 10) |
| SQL Server | 2019 or 2022 (Express, Developer or Standard) |
| SQL Server Management Studio (SSMS) or `sqlcmd` | any recent |
| Internet access to nuget.org | first build only |

## 2. Create the database

Follow `DATABASE-SETUP.md`. In short, in SSMS with **Query → SQLCMD Mode** on, open `Database/Install.sql`, change the
placeholder password in `CreateDatabase.sql` first, and run it. Or run each script in order:

1. `Database/CreateDatabase.sql`
2. `Database/Schema/01-Tables.sql`
3. `Database/Schema/02-Indexes-Triggers-Views.sql`
4. `Database/Seed/01-Seed.sql`
5. `Database/Seed/02-Arabic.sql`

The seed contains reference data only (roles, permissions, categories, notification templates, website pages, FAQ).
It creates **no users and no admin account**.

## 3. Configure the connection string

`Rently/appsettings.json` ships with a Windows-authentication connection string to `localhost`. If that matches your
machine you don't need to change anything. Otherwise, keep secrets out of files by using user secrets:

```
cd Rently
dotnet user-secrets set "ConnectionStrings:Rently" "Server=.\SQLEXPRESS;Database=Rently;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=True"
```

SQL authentication example (use the `rently_app` login created by `CreateDatabase.sql`):

```
Server=YOUR_SERVER;Database=Rently;User Id=rently_app;Password=<your password>;TrustServerCertificate=True;Encrypt=True
```

`Rently:PublicBaseUrl` must be the address customers use (it is used for Stripe return URLs and links in emails).

## 4. Run

Double-click `START-RENTLY.bat`, or:

```
dotnet restore Rently.sln
dotnet build Rently.sln
dotnet run --project Rently/Rently.csproj --urls "https://localhost:5001;http://localhost:5000"
```

## 5. First-run setup (secure first administrator)

There is **no default admin password**. On first start Rently writes a one-time setup code to
`Rently/App_Data/setup-token.txt` (the path is also written to the console log).

1. Open `https://localhost:5001/setup` (every page redirects there until setup is done).
2. Enter the setup code, your name, email and a strong password (12+ characters, upper/lower case, number, symbol).
3. The Super Admin account is created, the code file is deleted and `/setup` is permanently disabled.
4. Sign in at `https://localhost:5001/admin/login`.

## 6. Configure the marketplace (Admin → Settings)

* **Payment gateway** – starts in **Sandbox** mode (no money moves; pages and receipts are labelled "Sandbox").
  For Stripe, enter the secret key and webhook signing secret, add the webhook endpoint
  `https://<your-domain>/payments/webhook/stripe` in the Stripe dashboard (events: `checkout.session.completed`,
  `checkout.session.async_payment_succeeded`, `checkout.session.async_payment_failed`, `checkout.session.expired`,
  `charge.refunded`, `refund.updated`), switch the mode to **Test**, run a test booking, then switch to **Live**.
  For local webhook testing use the Stripe CLI: `stripe listen --forward-to https://localhost:5001/payments/webhook/stripe`.
* **Email** – SMTP host, port, TLS, username/password, sender. Use "Send test email".
* **SMS** – generic HTTPS JSON gateway (see the page for the request format). Use "Send test SMS".
* **Branding** – legal name, TRN, address (printed on receipts).
* **Commission** – 5% by default; changes apply to new bookings only.
* Add **Rently locations**, **staff** (invited by email to set their own password) and **roles**.

## 7. Where things are

| What | Where |
|---|---|
| Logs | `Rently/App_Data/logs/rently-YYYYMMDD.log` (30 days kept) |
| Uploaded files | `Rently/App_Data/uploads` (or `Rently:UploadsPath`) — outside the web root |
| Data-protection keys (encrypt stored secrets and IBANs) | `Rently/App_Data/keys` (or `Rently:KeysPath`) — **back these up**; without them stored secrets can't be decrypted |
| Background jobs | run every minute inside the app (reservations, overdue, deposits, refunds, notifications) |

## Troubleshooting

| Symptom | Fix |
|---|---|
| "ConnectionStrings:Rently is not configured" at start | Set the connection string (step 3). |
| Every page shows "Service temporarily unavailable" | SQL Server is unreachable or the scripts weren't run. Check the log. |
| `/setup` asks for a code you don't have | Open `Rently/App_Data/setup-token.txt`. Delete it and restart to generate a new one. |
| Emails show "Skipped" in Admin → Notifications → Delivery logs | Turn on "Send email" and configure SMTP. |
| Stripe payment stays "Pending" | The webhook isn't reaching the server or the signing secret is wrong; the return page also checks Stripe directly. |
