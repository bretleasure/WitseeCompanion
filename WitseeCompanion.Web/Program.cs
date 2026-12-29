using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Api;
using WitseeCompanion.Web.Accounts;
using WitseeCompanion.Web.Accounts.Oidc;
using WitseeCompanion.Web.Archive;
using WitseeCompanion.Web.Coach;
using WitseeCompanion.Web.Data;
using WitseeCompanion.Web.Measurements;
using WitseeCompanion.Web.Sessions;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSystemd();
builder.Logging.AddFilter("Microsoft.AspNetCore.Authentication.OpenIdConnect", LogLevel.None);
// OIDC linking returns an authorization code in the callback query string.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

builder.Services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((options, configuration) =>
{
    var proxyAddresses = configuration.GetSection("Proxy:KnownProxies").Get<string[]>() ?? [];
    if (proxyAddresses.Length == 0)
    {
        return;
    }

    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    if (configuration["Proxy:ForwardedForHeaderName"] is { Length: > 0 } headerName)
    {
        options.ForwardedForHeaderName = headerName;
    }
    options.RequireHeaderSymmetry = true;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    foreach (var address in proxyAddresses)
    {
        options.KnownProxies.Add(IPAddress.Parse(address));
    }
});

using var keyProtectionCertificate = LocalStorage.LoadKeyProtectionCertificate(builder.Configuration, builder.Environment);
var dataDirectory = LocalStorage.GetDataDirectory(builder.Configuration, builder.Environment);
var keyDirectory = LocalStorage.CreatePrivateDirectory(Path.Combine(dataDirectory.FullName, "keys"));
var connectionString = new SqliteConnectionStringBuilder
{
    DataSource = Path.Combine(dataDirectory.FullName, "witsee-companion.db")
}.ToString();

builder.Services.AddDbContext<CompanionDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = AccountAccess.MinimumPasswordLength;
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
})
    .AddEntityFrameworkStores<CompanionDbContext>();

var allowHttp = builder.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Hosting:AllowHttp");
builder.Services.Configure<CookiePolicyOptions>(options =>
    options.Secure = allowHttp ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always);
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.Name = "WitseeCompanion.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Events.OnRedirectToLogin = UseRelativeRedirect(options.Events.OnRedirectToLogin);
    options.Events.OnRedirectToAccessDenied = UseRelativeRedirect(options.Events.OnRedirectToAccessDenied);
    options.Events.OnSigningIn = context =>
    {
        context.Properties.Items.TryAdd(OidcHost.ApplicationSession, Guid.NewGuid().ToString("N"));
        return Task.CompletedTask;
    };
    options.Events.OnValidatePrincipal = OidcRegistration.ValidateApplicationCookieAsync;
});
builder.Services.AddCompanionOidc();
// Cookie policy marks the antiforgery cookie Secure at issuance even on an HTTP origin behind HTTPS.
builder.Services.AddAntiforgery();
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(AccountAccess.Administrator, policy => policy.RequireRole(AccountAccess.Administrator));
builder.Services.AddScoped<InitialSetup>();
builder.Services.AddScoped<AccountAdministration>();
builder.Services.AddScoped<WitseeCredentialService>();
builder.Services.AddScoped<ArchiveStore>();
builder.Services.AddScoped<ArchiveDeletions>();
builder.Services.AddScoped<ArchiveImporter>();
builder.Services.AddScoped<ArchiveSyncRequests>();
builder.Services.AddScoped<ArchiveSyncSchedule>();
builder.Services.AddSingleton<ArchiveSyncWorker>();
builder.Services.AddHostedService(services => services.GetRequiredService<ArchiveSyncWorker>());
builder.Services.AddScoped<SessionBrowser>();
builder.Services.AddScoped<BaselinePreferences>();
builder.Services.AddScoped<BallAppearanceStore>();
builder.Services.AddScoped<ThrowColumnPreferences>();
builder.Services.AddScoped<MeasurementPreferences>();
builder.Services.AddScoped<CoachPreferences>();
builder.Services.AddScoped<SessionCoachText>();
builder.Services.AddScoped<CoachPreparation>();
builder.Services.AddScoped<CoachEndpoints>();
builder.Services.AddScoped<CoachProviderCatalog>();
builder.Services.AddScoped<CoachConnections>();
builder.Services.AddScoped<CoachProviderClient>();
builder.Services.AddScoped<CoachGeneration>();
builder.Services.AddSingleton<CoachSendGate>();
builder.Services.AddHttpClient(CoachProviderClient.ClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
    .RemoveAllLoggers()
    .ConfigurePrimaryHttpMessageHandler(() => CoachProviderClient.CreateHandler(publicOnly: false));
builder.Services.AddHttpClient(CoachProviderClient.PersonalClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
    .RemoveAllLoggers()
    .ConfigurePrimaryHttpMessageHandler(() => CoachProviderClient.CreateHandler(publicOnly: true));
builder.Services.AddWitseeCompanion(builder.Configuration);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = (context, cancellationToken) =>
        new ValueTask(context.HttpContext.Response.WriteAsync("Too many attempts. Try again in a minute.", cancellationToken));
    options.AddPolicy(AccountAccess.SubmissionPolicy, context =>
    {
        if (!HttpMethods.IsPost(context.Request.Method))
        {
            return RateLimitPartition.GetNoLimiter("read");
        }

        var partitionKey = $"{context.GetEndpoint()?.DisplayName}:{context.Connection.RemoteIpAddress}";
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(1)
        });
    });
});

var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("WitseeCompanion.Web")
    .PersistKeysToFileSystem(keyDirectory);

if (keyProtectionCertificate is not null)
{
    dataProtection.ProtectKeysWithCertificate(keyProtectionCertificate);
}

builder.Services.AddRazorPages(options =>
    options.Conventions.AuthorizeFolder("/Admin", AccountAccess.Administrator));

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>().Database;
    await database.MigrateAsync();
    await app.Services.GetRequiredService<OidcRuntime>().ReloadAsync(
        scope.ServiceProvider.GetRequiredService<OidcSettingsStore>(), app.Lifetime.ApplicationStopping);
}

app.UseForwardedHeaders();
app.UseCookiePolicy();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets().AllowAnonymous();
app.MapRazorPages();

await app.RunAsync();

static Func<RedirectContext<CookieAuthenticationOptions>, Task> UseRelativeRedirect(
    Func<RedirectContext<CookieAuthenticationOptions>, Task> redirect) => context =>
{
    // Keep the browser's scheme and hostname when the proxy uses HTTP for the origin connection.
    context.RedirectUri = new Uri(context.RedirectUri, UriKind.Absolute).PathAndQuery;
    return redirect(context);
};
