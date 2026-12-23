namespace DeliveryTracker.Web.Services;

/// <summary>
/// ساعة التطبيق حسب المنطقة الزمنية من الإعدادات (مش ساعة السيرفر).
/// السيرفرات غالباً على UTC: بدون هيدا «اليوم» بيتغيّر الساعة 2 الصبح ببيروت بدل نص الليل.
/// </summary>
public static class AppClock
{
    public const string DefaultTimeZone = "Asia/Beirut";

    private static TimeZoneInfo _zone = Resolve(DefaultTimeZone) ?? TimeZoneInfo.Local;

    public static TimeZoneInfo Zone => _zone;

    /// <summary>الوقت هلّق بالمنطقة المختارة.</summary>
    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _zone);

    /// <summary>اليوم (التاريخ بس) بالمنطقة المختارة.</summary>
    public static DateTime Today => Now.Date;

    /// <summary>تحويل وقت محفوظ بـ UTC للمنطقة المختارة.</summary>
    public static DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);

    /// <summary>بيغيّر المنطقة. بيرجّع false إذا الاسم مش معروف.</summary>
    public static bool TrySet(string? id)
    {
        var zone = Resolve(id);
        if (zone is null) return false;
        _zone = zone;
        return true;
    }

    /// <summary>بيقبل أسماء متل Asia/Beirut (وعلى ويندوز كمان Middle East Standard Time).</summary>
    public static TimeZoneInfo? Resolve(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id.Trim());
        }
        catch (TimeZoneNotFoundException)
        {
            return null;
        }
        catch (InvalidTimeZoneException)
        {
            return null;
        }
    }
}
