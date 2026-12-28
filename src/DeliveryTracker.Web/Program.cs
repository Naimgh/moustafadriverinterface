using DeliveryTracker.Web.Components;
using DeliveryTracker.Web.Components.Account;
using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Web.Exports;
using DeliveryTracker.Web.Security;
using DeliveryTracker.Core.Services;
using DeliveryTracker.Core.Services.Import;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

// ---------- الخدمات ----------
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices();

// سلسلة الاتصال بـ MySQL من appsettings أو من متغيّرات البيئة على السيرفر
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("سلسلة الاتصال 'Default' غير موجودة بالإعدادات.");

// مع Blazor Server الأفضل نستعمل Factory: كل عملية بتاخد DbContext جديد
// (بيسجّل كمان AppDbContext كـ scoped، وهيدا اللي بيستعمله Identity)
builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseMySQL(connectionString));

// ---------- تسجيل الدخول ----------
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    })
    .AddIdentityCookies();

builder.Services.AddIdentityCore<AppUser>(options =>
    {
        // كلمة سر بسيطة: 6 أحرف على الأقل، بدون شروط أرقام ورموز
        options.Password.RequiredLength = 6;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredUniqueChars = 1;

        // بعد 5 محاولات غلط الحساب بيتقفل 5 دقايق
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.Lockout.AllowedForNewUsers = true;

        options.User.RequireUniqueEmail = false;
        options.SignIn.RequireConfirmedAccount = false;

        // مفاتيح أقصر حتى الجداول تزبط مع حدود الـ index بـ MySQL
        options.Stores.MaxLengthForKeys = 128;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddErrorDescriber<ArabicIdentityErrorDescriber>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/account/login";
    options.LogoutPath = "/account/logout";
    options.AccessDeniedPath = "/account/denied";
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;
});

// إذا انوقف حساب أو تغيّرت صلاحيته، بيطلع خلال 5 دقايق
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));

builder.Services.AddAuthorization();

// ---------- مفاتيح حماية الكوكيز ----------
// بتنحفظ بفولدر حتى إعادة تشغيل التطبيق أو السيرفر ما تطلّع كل المستخدمين.
// على السيرفر فيك تغيّر المكان من DataProtection:KeysPath.
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(keysPath))
    keysPath = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys");
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("DeliveryTracker");

// خدمات التطبيق
// الساعة حسب المنطقة الزمنية بالإعدادات، والمستخدم الحالي (الخدمات بتتأكّد من صلاحيته)
builder.Services.AddSingleton<IClock>(_ => new ZonedClock());
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, WebCurrentUser>();
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<DriverService>();
builder.Services.AddScoped<AreaService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<SettlementService>();
builder.Services.AddScoped<ImportService>();

// ---------- ورا nginx على السيرفر ----------
// nginx بيستلم HTTPS وبيبعت للتطبيق HTTP عادي. هيدا بيخلّي التطبيق يعرف إنو الطلب الأصلي كان HTTPS
// (مهم لكوكيز الدخول). بس الطلبات من نفس الجهاز (127.0.0.1) مصدّقة.
var behindProxy = builder.Configuration.GetValue<bool>("ReverseProxy:Enabled");
if (behindProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    });
}

var app = builder.Build();

if (behindProxy)
{
    app.UseForwardedHeaders();
}

// ---------- تحديث قاعدة البيانات تلقائياً (إذا مفعّل بالإعدادات) ----------
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    try
    {
        var factory = app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();
        using var db = factory.CreateDbContext();
        db.Database.Migrate();
    }
    catch (Exception ex)
    {
        // ما منوقّف التطبيق: الصفحة الرئيسية رح تبيّن إنو في مشكلة بقاعدة البيانات
        app.Logger.LogError(ex, "فشل تحديث قاعدة البيانات عند التشغيل");
    }
}

// ---------- الصلاحيات (مدير وموظف) لازم يكونوا موجودين ----------
try
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<UserService>().EnsureRolesAsync();

    // المنطقة الزمنية من الإعدادات
    var settings = await scope.ServiceProvider.GetRequiredService<SettingsService>().GetAsync();
    var clock = app.Services.GetRequiredService<IClock>();
    if (!clock.TrySetZone(settings.TimeZone))
        app.Logger.LogWarning("المنطقة الزمنية {TimeZone} مش معروفة، منستعمل {Default}", settings.TimeZone, clock.Zone.Id);
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "ما قدرنا نجهّز الصلاحيات أو الإعدادات");
}

// ---------- خط معالجة الطلبات ----------
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found");
if (!behindProxy)
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapAccountEndpoints();
app.MapExportEndpoints();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
