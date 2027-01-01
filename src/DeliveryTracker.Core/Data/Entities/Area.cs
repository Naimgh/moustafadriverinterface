namespace DeliveryTracker.Core.Data.Entities;

/// <summary>منطقة توصيل. القائمة بتتعدّل من صفحة الإعدادات.</summary>
public class Area
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>المنطقة الموقوفة ما بتطلع بقائمة الطلبيات الجديدة، بس بتضل بالطلبيات القديمة.</summary>
    public bool IsActive { get; set; } = true;
}
