namespace DeliveryTracker.Core.Data.Entities;

/// <summary>
/// تسكير درايفر بيوم: قديش كان عليه، قديش سلّم، والفرق اللي بيتدوّر لليوم الجاي.
/// الأرقام محفوظة وقت التسكير. طول ما في تسكير، طلبيات الدرايفر بهاليوم مقفولة.
/// </summary>
public class Settlement
{
    public int Id { get; set; }

    public int DriverId { get; set; }
    public Driver? Driver { get; set; }

    /// <summary>اليوم المسكّر (التاريخ بس).</summary>
    public DateTime Day { get; set; }

    public int DeliveredCount { get; set; }
    public int ReturnedCount { get; set; }

    /// <summary>المقبوض من الطلبيات الواصلة.</summary>
    public decimal CollectedAmount { get; set; }

    /// <summary>عمولة الدرايفر على الواصلة.</summary>
    public decimal Commission { get; set; }

    /// <summary>الباقي من التسكير اللي قبله (موجب: كان عليه، سالب: إلو).</summary>
    public decimal PreviousBalance { get; set; }

    /// <summary>المطلوب منه = (المقبوض − العمولة) + المدوّر.</summary>
    public decimal AmountDue { get; set; }

    /// <summary>اللي سلّمه فعلاً.</summary>
    public decimal AmountReceived { get; set; }

    /// <summary>الباقي = المطلوب − اللي سلّمه. بيتدوّر للتسكير الجاي.</summary>
    public decimal Balance { get; set; }

    public string? Notes { get; set; }

    public DateTime SettledAt { get; set; }

    /// <summary>اسم المستخدم اللي سكّر.</summary>
    public string SettledBy { get; set; } = string.Empty;
}
