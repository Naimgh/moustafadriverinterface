namespace DeliveryTracker.Core.Services;

/// <summary>
/// ساعة التطبيق حسب المنطقة الزمنية من الإعدادات (مش ساعة السيرفر).
/// السيرفرات غالباً على UTC: بدون هيدا «اليوم» بيتغيّر الساعة 2 الصبح ببيروت بدل نص الليل.
/// </summary>
public interface IClock
{
    TimeZoneInfo Zone { get; }

    /// <summary>الوقت هلّق بالمنطقة المختارة.</summary>
    DateTime Now { get; }

    /// <summary>اليوم (التاريخ بس) بالمنطقة المختارة.</summary>
    DateTime Today { get; }

    /// <summary>تحويل وقت محفوظ بـ UTC للمنطقة المختارة.</summary>
    DateTime ToLocal(DateTime utc);

    /// <summary>بيغيّر المنطقة. بيرجّع false إذا الاسم مش معروف.</summary>
    bool TrySetZone(string? id);
}

/// <summary>التطبيق العادي لـ <see cref="IClock"/>. وحدة لكل التطبيق (singleton).</summary>
public sealed class ZonedClock(TimeProvider time) : IClock
{
    public const string DefaultTimeZone = "Asia/Beirut";

    private TimeZoneInfo _zone = Resolve(DefaultTimeZone) ?? TimeZoneInfo.Utc;

    public ZonedClock() : this(TimeProvider.System) { }

    public TimeZoneInfo Zone => Volatile.Read(ref _zone);

    public DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, Zone);

    public DateTime Today => Now.Date;

    public DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    public bool TrySetZone(string? id)
    {
        var zone = Resolve(id);
        if (zone is null) return false;
        Volatile.Write(ref _zone, zone);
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
