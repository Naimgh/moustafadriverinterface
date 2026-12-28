using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Amazon.Lambda.AspNetCoreServer.Hosting;
using DeliveryTracker.Api;
using DeliveryTracker.Api.Endpoints;
using DeliveryTracker.Api.Security;
using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using DeliveryTracker.Core.Services.Import;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// On AWS Lambda (behind API Gateway HTTP API) this takes over; with `dotnet run` it does nothing.
builder.Services.AddAWSLambdaHosting(LambdaEventSource.HttpApi);

// ---------- database ----------
var connectionString = builder.Configuration.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("ConnectionStrings:Default is missing (appsettings.Development.json or an environment variable).");
builder.Services.AddDbContextFactory<AppDbContext>(options => options.UseMySQL(connectionString));

// ---------- sign-in: same ASP.NET Identity accounts and rules as the Blazor app ----------
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.AddIdentityCore<AppUser>(IdentitySetup.Configure)
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddErrorDescriber<ArabicIdentityErrorDescriber>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "dt_auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict; // the React app and the API share one address
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;

    // An API answers 401/403 instead of redirecting to a login page.
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

// A disabled user or changed role takes effect within 5 minutes, as in the Blazor app.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(ApiSetup.AdminPolicy, policy => policy.RequireRole(AppRoles.Admin));

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-XSRF-TOKEN";
    options.Cookie.Name = "dt_xsrf";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
});

// Brute-force protection on login (on top of the 5-attempt account lockout).
var loginPerMinute = builder.Configuration.GetValue("RateLimiting:LoginPerMinute", 10);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(ApiSetup.LoginPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = loginPerMinute, Window = TimeSpan.FromMinutes(1) }));
});

// ---------- JSON, errors, OpenAPI ----------
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddOpenApi();

// ---------- application services (from DeliveryTracker.Core) ----------
builder.Services.AddSingleton<IClock>(_ => new ZonedClock());
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, ApiCurrentUser>();
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<DriverService>();
builder.Services.AddScoped<AreaService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<SettlementService>();
builder.Services.AddScoped<ImportService>();
builder.Services.AddScoped<ImportCommitService>();
builder.Services.AddScoped<AuditService>();

var app = builder.Build();

// Roles and time zone, once per start (on Lambda: once per cold start).
try
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<UserService>().EnsureRolesAsync();
    var settings = await scope.ServiceProvider.GetRequiredService<SettingsService>().GetAsync();
    app.Services.GetRequiredService<IClock>().TrySetZone(settings.TimeZone);
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "Could not prepare roles or settings at startup");
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
    app.MapOpenApi(); // /openapi/v1.json

var api = app.MapGroup("/api/v1")
    .RequireAuthorization()
    .AddEndpointFilter<AntiforgeryHeaderFilter>();

AuthEndpoints.Map(api);
OrderEndpoints.Map(api);
AdminDataEndpoints.Map(api);
SettlementEndpoints.Map(api);
ImportEndpoints.Map(api);
UserEndpoints.Map(api);
AuditEndpoints.Map(api);

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

app.Run();

namespace DeliveryTracker.Api
{
    public static class ApiSetup
    {
        public const string AdminPolicy = "Admin";
        public const string LoginPolicy = "login";
    }
}

/// <summary>Lets the API tests start this app in memory.</summary>
public partial class Program;
