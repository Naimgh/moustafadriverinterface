namespace DeliveryTracker.Core.Data.Entities;

/// <summary>
/// منع التكرار: إذا نفس الطلب (نفس Idempotency-Key) انبعت مرّتين (مثلاً النت قطع وعاد)،
/// المرّة التانية بترجع نفس الجواب بدون ما تنحفظ الطلبية مرّتين. بينمحى بعد 24 ساعة.
/// </summary>
public class IdempotencyRecord
{
    public string UserName { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;

    /// <summary>بصمة الطلب (SHA-256): نفس المفتاح مع طلب مختلف بينرفض.</summary>
    public string RequestHash { get; set; } = string.Empty;

    /// <summary>فاضي = الطلب لسا عم يتنفّذ.</summary>
    public int? StatusCode { get; set; }

    public string? ResponseBody { get; set; }

    public DateTime CreatedAt { get; set; }
}
