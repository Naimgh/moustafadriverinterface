using Microsoft.AspNetCore.Identity;

namespace DeliveryTracker.Core.Services;

/// <summary>قواعد كلمة السر والقفل، نفسها للتطبيق (Blazor) وللـ API.</summary>
public static class IdentitySetup
{
    public static void Configure(IdentityOptions options)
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
    }
}
