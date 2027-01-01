namespace DeliveryTracker.Core.Data.Entities;

/// <summary>
/// سجل التغييرات: مين عمل شو ووقتيش، على الطلبيات والتسكير.
/// ما بينمحى من التطبيق. الأرقام قبل وبعد بـ <see cref="Changes"/> (JSON).
/// </summary>
public class AuditEntry
{
    public long Id { get; set; }

    /// <summary>الوقت بـ UTC.</summary>
    public DateTime At { get; set; }

    public string UserName { get; set; } = string.Empty;

    /// <summary>واحدة من <see cref="AuditActions"/>.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>"Order" أو "Settlement".</summary>
    public string Entity { get; set; } = string.Empty;

    /// <summary>رقم الطلبية، أو "رقم الدرايفر/اليوم" للتسكير.</summary>
    public string EntityId { get; set; } = string.Empty;

    /// <summary>JSON: للإضافة والحذف كل القيم، للتعديل بس اللي تغيّر [قبل، بعد].</summary>
    public string? Changes { get; set; }
}

public static class AuditActions
{
    public const string Created = "Created";
    public const string Updated = "Updated";
    public const string StatusChanged = "StatusChanged";
    public const string Deleted = "Deleted";
    public const string Settled = "Settled";
    public const string Reopened = "Reopened";
}
