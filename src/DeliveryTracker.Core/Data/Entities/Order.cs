namespace DeliveryTracker.Core.Data.Entities;

public enum OrderStatus
{
    /// <summary>مع الدرايفر، قيد التوصيل.</summary>
    Assigned = 1,

    /// <summary>وصلت: الدرايفر قبض سعرها وبياخد عمولته.</summary>
    Delivered = 2,

    /// <summary>رجعت (الزبون رفض أو ما ردّ): لا مبلغ ولا عمولة.</summary>
    Returned = 3,
}

/// <summary>طلبية توصيل.</summary>
public class Order
{
    public int Id { get; set; }

    /// <summary>يوم الطلبية (التاريخ بس، بدون ساعة). التسكير اليومي بيمشي عليه.</summary>
    public DateTime OrderDate { get; set; }

    /// <summary>رقم الطلبية أو المرجع (اختياري).</summary>
    public string? Reference { get; set; }

    public string? CustomerName { get; set; }

    /// <summary>هاتف الزبون بعد التنظيف (أرقام بس).</summary>
    public string CustomerPhone { get; set; } = string.Empty;

    public int AreaId { get; set; }
    public Area? Area { get; set; }

    public string? Address { get; set; }

    /// <summary>السعر اللي بيقبضه الدرايفر من الزبون.</summary>
    public decimal Amount { get; set; }

    public int DriverId { get; set; }
    public Driver? Driver { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Assigned;

    /// <summary>
    /// عمولة الدرايفر عن هالطلبية، محفوظة وقت التوزيع.
    /// إذا تغيّرت العمولة بالإعدادات بعدين، الطلبيات القديمة ما بتتأثّر.
    /// بتنحسب بس إذا الطلبية وصلت.
    /// </summary>
    public decimal Commission { get; set; }

    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? DeliveredAt { get; set; }

    /// <summary>
    /// رقم النسخة: بيزيد مع كل تعديل. إذا حدا تاني عدّل الطلبية بعد ما فتحتها، الحفظ بينرفض
    /// بدل ما يمحي تعديله.
    /// </summary>
    public int Version { get; set; } = 1;
}
