using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace DeliveryTracker.Core.Services.Import;

/// <summary>نتيجة استيراد طلبية وحدة.</summary>
public record ImportOutcome(TaskListRow Row, string? Error);

/// <summary>
/// الاستيراد من PDF: مطابقة الدرايفر والمنطقة (مع ذاكرة)، كشف المكرّر، والحفظ.
/// </summary>
public class ImportService(IDbContextFactory<AppDbContext> dbFactory, OrderService orderService)
{
    /// <summary>تنظيف النص للمطابقة: أحرف صغيرة، بدون فراغات زيادة.</summary>
    public static string Normalize(string? text) =>
        string.Join(' ', (text ?? string.Empty).Trim().ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// بيلاقي منطقة لكل عنوان: أوّل شي من الذاكرة، بعدين اسم منطقة مطابق تماماً.
    /// اللي ما بيتطابق بيرجع null (بيختارو المستخدم).
    /// </summary>
    public async Task<Dictionary<string, int?>> MatchAreasAsync(IEnumerable<string> addresses)
    {
        var keys = addresses.Select(Normalize).Where(k => k.Length > 0).Distinct().ToList();
        await using var db = await dbFactory.CreateDbContextAsync();

        var areas = await db.Areas.AsNoTracking().Where(a => a.IsActive).ToListAsync();
        var aliases = await db.ImportAliases.AsNoTracking()
            .Where(a => a.Kind == ImportAlias.AreaKind && keys.Contains(a.Text))
            .ToDictionaryAsync(a => a.Text, a => a.TargetId);

        var result = new Dictionary<string, int?>();
        foreach (var key in keys)
        {
            int? match = null;
            if (aliases.TryGetValue(key, out var aliasId) && areas.Any(a => a.Id == aliasId))
                match = aliasId;
            else
                match = areas.FirstOrDefault(a => Normalize(a.Name) == key)?.Id;
            result[key] = match;
        }
        return result;
    }

    /// <summary>
    /// بيلاقي درايفر لكل اسم بالملف: الذاكرة، بعدين اسم مطابق، بعدين اسم بيبلّش متلو
    /// (متل «mostafa jnub» ↔ «Mostafa»).
    /// </summary>
    public async Task<Dictionary<string, int?>> MatchDriversAsync(IEnumerable<string> names)
    {
        var keys = names.Select(Normalize).Where(k => k.Length > 0).Distinct().ToList();
        await using var db = await dbFactory.CreateDbContextAsync();

        var drivers = await db.Drivers.AsNoTracking().Where(d => d.IsActive).ToListAsync();
        var aliases = await db.ImportAliases.AsNoTracking()
            .Where(a => a.Kind == ImportAlias.DriverKind && keys.Contains(a.Text))
            .ToDictionaryAsync(a => a.Text, a => a.TargetId);

        var result = new Dictionary<string, int?>();
        foreach (var key in keys)
        {
            int? match = null;
            if (aliases.TryGetValue(key, out var aliasId) && drivers.Any(d => d.Id == aliasId))
            {
                match = aliasId;
            }
            else
            {
                var exact = drivers.Where(d => Normalize(d.Name) == key).ToList();
                if (exact.Count == 1)
                {
                    match = exact[0].Id;
                }
                else
                {
                    // بس إذا في واحد بس بيطابق، حتى ما نغلط بين درايفرين
                    var partial = drivers.Where(d =>
                    {
                        var n = Normalize(d.Name);
                        return n.Length >= 3 && (key.StartsWith(n + " ") || n.StartsWith(key + " "));
                    }).ToList();
                    if (partial.Count == 1) match = partial[0].Id;
                }
            }
            result[key] = match;
        }
        return result;
    }

    /// <summary>أرقام الطلبيات (Issue Num) اللي موجودة من قبل بالنظام.</summary>
    public async Task<HashSet<string>> GetExistingReferencesAsync(IEnumerable<string> references)
    {
        var refs = references.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct().ToList();
        if (refs.Count == 0) return [];
        await using var db = await dbFactory.CreateDbContextAsync();
        var found = await db.Orders.AsNoTracking()
            .Where(o => o.Reference != null && refs.Contains(o.Reference))
            .Select(o => o.Reference!)
            .ToListAsync();
        return found.ToHashSet();
    }

    /// <summary>بيحفظ بالذاكرة إنو هالنص = هالمنطقة/الدرايفر.</summary>
    public async Task RememberAsync(string kind, string text, int targetId)
    {
        var key = Normalize(text);
        if (key.Length == 0 || key.Length > 150) return;

        await using var db = await dbFactory.CreateDbContextAsync();
        var existing = await db.ImportAliases.FirstOrDefaultAsync(a => a.Kind == kind && a.Text == key);
        if (existing is null)
            db.ImportAliases.Add(new ImportAlias { Kind = kind, Text = key, TargetId = targetId });
        else
            existing.TargetId = targetId;
        await db.SaveChangesAsync();
    }

    /// <summary>بيحفظ الطلبيات وحدة وحدة (بنفس شروط الإدخال العادي: يوم مسكّر، درايفر موقوف، ...).</summary>
    public async Task<List<ImportOutcome>> ImportAsync(IEnumerable<(TaskListRow Row, Order Order)> items)
    {
        var outcomes = new List<ImportOutcome>();
        foreach (var (row, order) in items)
        {
            string? error;
            try
            {
                error = await orderService.SaveAsync(order);
            }
            catch (Exception ex)
            {
                error = ex.GetBaseException().Message;
            }
            outcomes.Add(new ImportOutcome(row, error));
        }
        return outcomes;
    }
}
