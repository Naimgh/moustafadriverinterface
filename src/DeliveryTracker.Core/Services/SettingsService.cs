using System.Globalization;
using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace DeliveryTracker.Core.Services;

/// <summary>الإعدادات العامة بشكل مرتّب بدل مفتاح وقيمة.</summary>
public class GeneralSettings
{
    public string CompanyName { get; set; } = "شركة التوصيل";
    public string CurrencyCode { get; set; } = "USD";
    public string CurrencySymbol { get; set; } = "$";
    public decimal DefaultDeliveryFee { get; set; } = 1.5m;
    public string TimeZone { get; set; } = ZonedClock.DefaultTimeZone;

    /// <summary>عرض مبلغ مع رمز العملة، مثلاً 1.5 $</summary>
    public string Money(decimal amount) => $"{amount.ToString("0.##", CultureInfo.InvariantCulture)} {CurrencySymbol}";
}

/// <summary>قراءة وحفظ الإعدادات من جدول Settings.</summary>
public class SettingsService(IDbContextFactory<AppDbContext> dbFactory, IClock clock, ICurrentUser currentUser)
{
    private static readonly Dictionary<string, string> Descriptions = new()
    {
        [SettingKeys.CompanyName] = "اسم الشركة على الواجهة والتقارير",
        [SettingKeys.CurrencyCode] = "رمز العملة الأساسية",
        [SettingKeys.CurrencySymbol] = "الرمز اللي بيطلع جنب المبالغ",
        [SettingKeys.DefaultDeliveryFee] = "عمولة الدرايفر الافتراضية عن كل طلبية واصلة",
        [SettingKeys.TimeZone] = "المنطقة الزمنية لتحديد اليوم (مثلاً Asia/Beirut)",
    };

    public async Task<GeneralSettings> GetAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var values = await db.Settings.AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.Value);

        var result = new GeneralSettings();
        if (values.TryGetValue(SettingKeys.CompanyName, out var name) && !string.IsNullOrWhiteSpace(name))
            result.CompanyName = name;
        if (values.TryGetValue(SettingKeys.CurrencyCode, out var code) && !string.IsNullOrWhiteSpace(code))
            result.CurrencyCode = code;
        if (values.TryGetValue(SettingKeys.CurrencySymbol, out var symbol) && !string.IsNullOrWhiteSpace(symbol))
            result.CurrencySymbol = symbol;
        if (values.TryGetValue(SettingKeys.DefaultDeliveryFee, out var fee)
            && decimal.TryParse(fee, NumberStyles.Number, CultureInfo.InvariantCulture, out var feeValue))
            result.DefaultDeliveryFee = feeValue;
        if (values.TryGetValue(SettingKeys.TimeZone, out var tz) && !string.IsNullOrWhiteSpace(tz))
            result.TimeZone = tz;

        return result;
    }

    /// <summary>للمدير بس.</summary>
    public async Task SaveAsync(GeneralSettings settings)
    {
        await currentUser.EnsureAdminAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var existing = await db.Settings.ToDictionaryAsync(s => s.Key);

        void Set(string key, string value)
        {
            if (existing.TryGetValue(key, out var row))
            {
                row.Value = value;
            }
            else
            {
                db.Settings.Add(new AppSetting { Key = key, Value = value, Description = Descriptions.GetValueOrDefault(key) });
            }
        }

        Set(SettingKeys.CompanyName, settings.CompanyName.Trim());
        Set(SettingKeys.CurrencyCode, settings.CurrencyCode.Trim().ToUpperInvariant());
        Set(SettingKeys.CurrencySymbol, settings.CurrencySymbol.Trim());
        Set(SettingKeys.DefaultDeliveryFee, settings.DefaultDeliveryFee.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.TimeZone, settings.TimeZone.Trim());

        await db.SaveChangesAsync();

        // الساعة بتمشي عالمنطقة الجديدة فوراً
        clock.TrySetZone(settings.TimeZone);
    }
}
