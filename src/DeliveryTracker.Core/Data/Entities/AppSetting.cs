namespace DeliveryTracker.Core.Data.Entities;

/// <summary>
/// إعداد عام بالنظام على شكل مفتاح وقيمة (اسم الشركة، العملة، ...).
/// أي قيمة بدك تغيّرها بدون ما نلمس الكود بتنحط هون.
/// </summary>
public class AppSetting
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string? Description { get; set; }
}
