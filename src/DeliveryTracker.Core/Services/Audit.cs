using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace DeliveryTracker.Core.Services;

/// <summary>بيعمل أسطر سجل التغييرات. السطر بينحفظ بنفس الـ SaveChanges مع التغيير نفسه.</summary>
public static class Audit
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // العربي بيضل مقروء
    };

    public static AuditEntry Entry(string? userName, string action, string entity, string entityId, object? changes) => new()
    {
        At = DateTime.UtcNow,
        UserName = string.IsNullOrWhiteSpace(userName) ? "?" : userName,
        Action = action,
        Entity = entity,
        EntityId = entityId,
        Changes = changes is null ? null : Truncate(JsonSerializer.Serialize(changes, Json), 4000),
    };

    /// <summary>القيم المهمّة بطلبية، للمقارنة قبل وبعد.</summary>
    public static Dictionary<string, object?> Snapshot(Order o) => new()
    {
        ["orderDate"] = o.OrderDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["reference"] = o.Reference,
        ["customerName"] = o.CustomerName,
        ["customerPhone"] = o.CustomerPhone,
        ["areaId"] = o.AreaId,
        ["address"] = o.Address,
        ["amount"] = o.Amount,
        ["driverId"] = o.DriverId,
        ["status"] = o.Status.ToString(),
        ["commission"] = o.Commission,
        ["notes"] = o.Notes,
    };

    /// <summary>بس اللي تغيّر: { "amount": [10, 12] }. فاضي إذا ما تغيّر شي.</summary>
    public static Dictionary<string, object?[]> Diff(Dictionary<string, object?> before, Dictionary<string, object?> after) =>
        after.Where(kv => !Equals(before.GetValueOrDefault(kv.Key), kv.Value))
            .ToDictionary(kv => kv.Key, kv => new[] { before.GetValueOrDefault(kv.Key), kv.Value });

    public static string SettlementId(int driverId, DateTime day) =>
        $"{driverId}/{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];
}

/// <summary>قراءة سجل التغييرات (للمدير).</summary>
public class AuditService(IDbContextFactory<AppDbContext> dbFactory, ICurrentUser currentUser)
{
    public async Task<List<AuditEntry>> GetAsync(string? entity, string? entityId, DateTime? fromUtc, DateTime? toUtc, int limit = 200)
    {
        await currentUser.EnsureAdminAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var query = db.AuditLog.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(entity)) query = query.Where(a => a.Entity == entity);
        if (!string.IsNullOrWhiteSpace(entityId)) query = query.Where(a => a.EntityId == entityId);
        if (fromUtc is DateTime f) query = query.Where(a => a.At >= f);
        if (toUtc is DateTime t) query = query.Where(a => a.At < t);
        return await query.OrderByDescending(a => a.Id).Take(Math.Clamp(limit, 1, 500)).ToListAsync();
    }
}
