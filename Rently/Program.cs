using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;
using Serilog;
using Serilog.Events;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false); // don't advertise the server software (QA F-14)
var appData = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(Path.Combine(appData, "logs"));

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File(Path.Combine(appData, "logs", "rently-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30)
    .CreateLogger();
builder.Host.UseSerilog();

try
{
    // ---- Configuration checks (fail fast with a readable message) ----
    var cs = builder.Configuration.GetConnectionString("Rently");
    if (string.IsNullOrWhiteSpace(cs) || cs.Contains("CHANGE_ME", StringComparison.Ordinal))
        throw new InvalidOperationException("ConnectionStrings:Rently is not configured. Copy appsettings.example.json values into appsettings.json, user secrets or environment variables (see SETUP.md).");

    var s = builder.Services;
    s.AddHttpContextAccessor();
    s.AddMemoryCache();
    s.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(builder.Configuration["Rently:KeysPath"] is { Length: > 0 } kp ? kp : Path.Combine(appData, "keys")))
        .SetApplicationName("Rently");

    // ---- Data and services ----
    s.AddSingleton<IDb, Db>();
    s.AddSingleton<IListService, ListService>();
    s.AddSingleton<ISecretProtector, SecretProtector>();
    s.AddSingleton<ISettingsService, SettingsService>();
    s.AddSingleton<ICurrencyService, CurrencyService>();
    s.AddSingleton<IClock, SystemClock>();
    s.AddSingleton<Fmt>();
    s.AddSingleton(Loc.Load(Path.Combine(builder.Environment.ContentRootPath, "Resources", "ar")));
    s.AddSingleton<IPermissionService, PermissionService>();
    s.AddScoped<IAuditService, AuditService>();
    s.AddScoped<IAuthService, AuthService>();
    s.AddScoped<IFileStorage, FileStorage>();
    s.AddScoped<INotificationService, NotificationService>();
    s.AddScoped<IBookingService, BookingService>();
    s.AddScoped<IFinanceService, FinanceService>();
    s.AddScoped<IPaymentService, PaymentService>();
    s.AddScoped<IDisputeService, DisputeService>();
    s.AddScoped<ICommunityService, CommunityService>();
    s.AddScoped<IPdfService, PdfService>();
    s.AddScoped<IExportService, ExportService>();
    s.AddScoped<IReportService, ReportService>();
    s.AddSingleton<IEmailSender, SmtpEmailSender>();
    s.AddSingleton<ISmsSender, HttpSmsSender>();
    s.AddHttpClient("stripe", c => { c.BaseAddress = new Uri("https://api.stripe.com/"); c.Timeout = TimeSpan.FromSeconds(30); });
    s.AddHttpClient("sms", c => c.Timeout = TimeSpan.FromSeconds(20));
    s.AddHostedService<BackgroundJobs>();
    s.AddHostedService<StartupTasks>();

    // ---- Authentication: separate cookies for users and staff ----
    var secure = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    // Optional embedding inside another site's frame (e.g. a marketplace demo bar). Off unless Rently:Embed:FrameAncestors is set.
    var embeddable = !string.IsNullOrWhiteSpace(builder.Configuration["Rently:Embed:FrameAncestors"]);
    s.AddAuthentication(AuthConstants.SmartScheme)
        .AddPolicyScheme(AuthConstants.SmartScheme, "Rently", o => o.ForwardDefaultSelector = ctx =>
            ctx.Request.Path.StartsWithSegments("/admin") ? AuthConstants.AdminScheme : AuthConstants.UserScheme)
        .AddCookie(AuthConstants.UserScheme, o =>
        {
            o.Cookie.Name = "rently.auth";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.Cookie.SecurePolicy = secure;
            o.LoginPath = "/account/login";
            o.LogoutPath = "/account/logout";
            o.AccessDeniedPath = "/error/403";
            o.SlidingExpiration = false;
            o.ExpireTimeSpan = TimeSpan.FromDays(30);
            o.Events.OnValidatePrincipal = SessionValidator.ValidateAsync;
            o.Events.OnRedirectToLogin = ctx => { ctx.Response.Redirect(ctx.RedirectUri.Replace("?ReturnUrl=", "?returnUrl=")); return Task.CompletedTask; };
        })
        .AddCookie(AuthConstants.AdminScheme, o =>
        {
            o.Cookie.Name = "rently.admin";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = secure;
            o.Cookie.Path = "/admin";
            o.LoginPath = "/admin/login";
            o.LogoutPath = "/admin/logout";
            o.AccessDeniedPath = "/error/403";
            o.SlidingExpiration = false;
            o.ExpireTimeSpan = TimeSpan.FromHours(12);
            o.Events.OnValidatePrincipal = SessionValidator.ValidateAsync;
            o.Events.OnRedirectToLogin = ctx => { ctx.Response.Redirect(ctx.RedirectUri.Replace("?ReturnUrl=", "?returnUrl=")); return Task.CompletedTask; };
        });
    s.AddAuthorization(o =>
    {
        o.AddPolicy(AuthConstants.CustomerPolicy, p => p.AddAuthenticationSchemes(AuthConstants.UserScheme).RequireAuthenticatedUser().RequireClaim(AuthConstants.ClaimKind, "user"));
        o.AddPolicy(AuthConstants.MemberPolicy, p => p.AddAuthenticationSchemes(AuthConstants.UserScheme).RequireAuthenticatedUser().RequireClaim(AuthConstants.ClaimKind, "user").RequireRole("Member"));
        o.AddPolicy(AuthConstants.StaffPolicy, p => p.AddAuthenticationSchemes(AuthConstants.AdminScheme).RequireAuthenticatedUser().RequireClaim(AuthConstants.ClaimKind, "staff"));
    });

    // ---- Abuse protection ----
    s.AddRateLimiter(o =>
    {
        o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "x",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        o.AddPolicy("write", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "x",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        o.AddPolicy("webhook", ctx => RateLimitPartition.GetFixedWindowLimiter("webhook",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 300, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    });

    s.AddAntiforgery(o => { o.Cookie.Name = "rently.af"; o.Cookie.SecurePolicy = secure; o.HeaderName = "X-CSRF-TOKEN"; o.SuppressXFrameOptionsHeader = embeddable; });
    s.AddControllersWithViews(o =>
    {
        o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
        o.Filters.Add<DbUnavailableFilter>();
        o.Filters.Add<FriendlyModelErrorsFilter>();
    });
    s.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => { o.MultipartBodyLengthLimit = 25 * 1024 * 1024; o.ValueCountLimit = 2000; });
    s.Configure<ForwardedHeadersOptions>(o => { o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto; });
    if (!builder.Environment.IsDevelopment()) s.AddHsts(o => { o.MaxAge = TimeSpan.FromDays(365); o.IncludeSubDomains = true; });

    var app = builder.Build();

    app.UseForwardedHeaders();
    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/error/500");
        app.UseHsts();
    }
    else
    {
        app.UseExceptionHandler("/error/500"); // friendly page in all environments; details go to the log
    }
    app.UseStatusCodePagesWithReExecute("/error/{0}");
    app.UseMiddleware<SecurityHeadersMiddleware>();
    if (embeddable)
    {
        // Inside a cross-site frame the browser only sends cookies marked SameSite=None; Secure. "Partitioned" (CHIPS) keeps the
        // framed copy's cookies separate from a direct visit. Anti-forgery tokens still protect every POST.
        static void Embed(CookieOptions c) { c.SameSite = SameSiteMode.None; c.Secure = true; if (!c.Extensions.Contains("Partitioned")) c.Extensions.Add("Partitioned"); }
        app.UseCookiePolicy(new CookiePolicyOptions
        {
            MinimumSameSitePolicy = SameSiteMode.None,
            Secure = CookieSecurePolicy.Always,
            OnAppendCookie = c => Embed(c.CookieOptions),
            OnDeleteCookie = c => Embed(c.CookieOptions),
        });
    }
    app.UseHttpsRedirection();
    app.UseStaticFiles(new StaticFileOptions
    {
        OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "public,max-age=604800"
    });
    app.UseSerilogRequestLogging();
    app.UseMiddleware<LanguageMiddleware>();
    app.UseMiddleware<MaintenanceMiddleware>();
    app.UseRouting();
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseMiddleware<SetupGateMiddleware>();
    app.UseAuthorization();
    app.UseMiddleware<NoCacheForAuthenticatedMiddleware>();

    app.MapControllerRoute("areas", "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");
    app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");

    Log.Information("Rently starting ({Env})", app.Environment.EnvironmentName);
    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Rently failed to start");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program { }
