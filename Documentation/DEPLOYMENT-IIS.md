# Rently — deploying to IIS (Windows Server)

## 1. Server prerequisites

1. Windows Server 2019/2022 with IIS (Web Server role) and the **ASP.NET Core 10 Hosting Bundle** installed
   (restart IIS after installing: `net stop was /y` then `net start w3svc`).
2. SQL Server 2019+ reachable from the web server; database created with the scripts (see `DATABASE-SETUP.md`).
3. A TLS certificate for your domain bound to the site (HTTPS is required: cookies are `Secure`, HSTS is enabled
   outside Development).

## 2. Publish

```
dotnet publish Rently/Rently.csproj -c Release -o C:\inetpub\rently
```
`App_Data` and `appsettings.Development.json` are excluded from publish on purpose.

## 3. Folders outside the web root

Create, for example:

```
D:\RentlyData\keys      (data-protection keys)
D:\RentlyData\uploads   (uploaded files)
D:\RentlyData\logs      (optional, if you change the log path)
D:\RentlyBackups        (SQL backups – must be writable by the SQL Server service account)
```
Grant the app pool identity (`IIS AppPool\Rently`) **Modify** on `keys`, `uploads` and the site's `App_Data`
(logs and setup code). Grant nothing else write access.

## 4. Configuration (no secrets in files)

Set environment variables on the app pool (IIS Manager → Configuration Editor → `system.applicationHost/applicationPools`
→ environmentVariables) or in `web.config` `<environmentVariables>` **only if the file is protected**:

| Variable | Example |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__Rently` | `Server=SQL01;Database=Rently;User Id=rently_app;Password=…;Encrypt=True;TrustServerCertificate=False` |
| `Rently__PublicBaseUrl` | `https://rently.ae` |
| `Rently__KeysPath` | `D:\RentlyData\keys` |
| `Rently__UploadsPath` | `D:\RentlyData\uploads` |
| `Rently__BackupPath` | `D:\RentlyBackups` |
| `AllowedHosts` | `rently.ae;www.rently.ae` |

Stripe, SMTP and SMS credentials are entered in **Admin → Settings** and stored encrypted with the data-protection keys.

For Windows authentication to SQL Server instead of a SQL login, grant the app pool identity a SQL login/user with the
same roles as `rently_app`.

## 5. IIS site

* Application pool: **No Managed Code**, Integrated pipeline, identity `ApplicationPoolIdentity`,
  **Start Mode = AlwaysRunning** and site **Preload Enabled = True** (background jobs run inside the app: reservations,
  overdue rentals, deposit release, refunds and notification delivery need the process to stay alive).
  Set **Idle Time-out = 0**.
* Bindings: HTTPS 443 with your certificate; HTTP 80 only to redirect.
* Request limits: uploads are limited to 25 MB in the app; set IIS `maxAllowedContentLength` to at least 26214400.
* Remove the `X-Powered-By` header in IIS (the app removes `Server`).

## 6. Reverse proxy / load balancer

The app honours `X-Forwarded-For` and `X-Forwarded-Proto`. If you run more than one server, share the keys folder
(or use a shared keys location) and run background jobs on one node only.

## 7. After deployment

1. Browse `https://your-domain/setup`, enter the code from `App_Data\setup-token.txt`, create the first administrator.
2. Admin → Settings: branding, payment gateway (start Sandbox → Test → Live), email, SMS, admin alert recipients.
3. Admin → Settings → Security: consider an admin IP allow-list.
4. Stripe dashboard: add the webhook endpoint `https://your-domain/payments/webhook/stripe`.
5. Run a test booking end to end in Test mode, including a refund.
6. Check `App_Data\logs` and Admin → Settings → System information.

## 8. Updating

1. Turn on maintenance mode (Admin → Settings → General).
2. Back up the database, keys and uploads.
3. Run any new scripts in `Database/UpgradeScripts` in order.
4. Publish the new build over the site folder (an `app_offline.htm` stops the app during the copy).
5. Turn maintenance mode off.
