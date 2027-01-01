namespace DeliveryTracker.Core.Data.Entities;

/// <summary>
/// درايفر (سائق توصيل). عدد الدرايفرية مش محدود: بتزيد وبتوقّف من شاشة الدرايفرية.
/// </summary>
public class Driver
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>رقم الهاتف بعد التنظيف (أرقام بس، مع + بالأول إذا موجودة).</summary>
    public string Phone { get; set; } = string.Empty;

    public string? Notes { get; set; }

    /// <summary>
    /// عمولة خاصة عن كل طلبية واصلة. إذا فاضية بيستعمل العمولة الافتراضية من الإعدادات.
    /// </summary>
    public decimal? CommissionPerOrder { get; set; }

    /// <summary>الدرايفر الموقوف ما بيطلع بقائمة توزيع الطلبيات، بس بيضل بالتقارير.</summary>
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }
}
