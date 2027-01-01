namespace DeliveryTracker.Core.Data;

/// <summary>
/// أسماء مفاتيح الإعدادات بمكان واحد حتى ما نكتبها غلط بأكتر من مكان.
/// </summary>
public static class SettingKeys
{
    public const string CompanyName = "CompanyName";
    public const string CurrencyCode = "CurrencyCode";
    public const string CurrencySymbol = "CurrencySymbol";

    /// <summary>عمولة الدرايفر الافتراضية عن كل طلبية واصلة (محفوظة بصيغة 1.5).</summary>
    public const string DefaultDeliveryFee = "DefaultDeliveryFee";

    /// <summary>المنطقة الزمنية لتحديد «اليوم»، مثلاً Asia/Beirut.</summary>
    public const string TimeZone = "TimeZone";
}
