namespace DeliveryTracker.Core.Data.Entities;

/// <summary>
/// ذاكرة الاستيراد: نص من ملف PDF (متل «soour» أو «mostafa jnub») ومين بيقابله عنّا
/// (منطقة أو درايفر). حتى الملفات الجاية تتطابق لحالها.
/// </summary>
public class ImportAlias
{
    public const string AreaKind = "Area";
    public const string DriverKind = "Driver";

    public int Id { get; set; }

    /// <summary>Area أو Driver.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>النص من الملف بعد التنظيف (أحرف صغيرة، فراغ واحد).</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>رقم المنطقة أو الدرايفر.</summary>
    public int TargetId { get; set; }
}
