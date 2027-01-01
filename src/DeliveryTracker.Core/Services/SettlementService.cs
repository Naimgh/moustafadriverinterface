using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace DeliveryTracker.Core.Services;

/// <summary>سطر درايفر بصفحة التسكير ليوم معيّن.</summary>
public record SettlementRow(
    int DriverId,
    string DriverName,
    string DriverPhone,
    DaySummary Summary,
    decimal PreviousBalance,
    Settlement? Settled,
    bool CanReopen)
{
    public bool IsSettled => Settled is not null;

    /// <summary>عنده طلبيات لسا قيد التوصيل: ما بيتسكّر.</summary>
    public bool HasOpenOrders => Summary.Assigned > 0;

    /// <summary>صافي هاليوم بس (بدون المدوّر).</summary>
    public decimal DayNet => Settled is { } s ? s.CollectedAmount - s.Commission : Summary.Net;

    /// <summary>المدوّر من قبل.</summary>
    public decimal Carried => Settled?.PreviousBalance ?? PreviousBalance;

    /// <summary>المطلوب = صافي اليوم + المدوّر.</summary>
    public decimal Due => Settled?.AmountDue ?? Summary.Net + PreviousBalance;
}

/// <summary>
/// التسكير اليومي: حساب كل درايفر، تسجيل اللي سلّمه، تدوير الفرق، وقفل الطلبيات.
/// </summary>
public class SettlementService(IDbContextFactory<AppDbContext> dbFactory, ICurrentUser currentUser)
{
    /// <summary>
    /// سطر لكل درايفر عنده طلبيات بهاليوم، أو مسكّر بهاليوم، أو عليه/إلو مبلغ مدوّر من قبل.
    /// </summary>
    public async Task<List<SettlementRow>> GetDayAsync(DateTime day)
    {
        var date = day.Date;
        await using var db = await dbFactory.CreateDbContextAsync();

        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.OrderDate == date)
            .ToListAsync();

        var settledToday = await db.Settlements.AsNoTracking()
            .Where(s => s.Day == date)
            .ToDictionaryAsync(s => s.DriverId);

        // آخر تسكير قبل هاليوم لكل درايفر (منه منعرف المدوّر)
        var lastBefore = (await db.Settlements.AsNoTracking()
                .Where(s => s.Day < date)
                .ToListAsync())
            .GroupBy(s => s.DriverId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Day).First());

        // آخر تسكير بالمطلق لكل درايفر (بس الأخير بينفتح)
        var latestDay = (await db.Settlements.AsNoTracking()
                .GroupBy(s => s.DriverId)
                .Select(g => new { DriverId = g.Key, Day = g.Max(s => s.Day) })
                .ToListAsync())
            .ToDictionary(x => x.DriverId, x => x.Day);

        var driverIds = orders.Select(o => o.DriverId)
            .Concat(settledToday.Keys)
            .Concat(lastBefore.Where(kv => kv.Value.Balance != 0).Select(kv => kv.Key))
            .Distinct()
            .ToList();

        var drivers = await db.Drivers.AsNoTracking()
            .Where(d => driverIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id);

        return driverIds
            .Select(id =>
            {
                drivers.TryGetValue(id, out var driver);
                settledToday.TryGetValue(id, out var settled);
                var previous = lastBefore.TryGetValue(id, out var last) ? last.Balance : 0m;
                var canReopen = settled is not null
                    && latestDay.TryGetValue(id, out var latest) && latest == date;

                return new SettlementRow(
                    id,
                    driver?.Name ?? $"#{id}",
                    driver?.Phone ?? string.Empty,
                    DaySummary.From(orders.Where(o => o.DriverId == id)),
                    previous,
                    settled,
                    canReopen);
            })
            .OrderBy(r => r.IsSettled)
            .ThenByDescending(r => r.Due)
            .ThenBy(r => r.DriverName)
            .ToList();
    }

    /// <summary>
    /// تسكير درايفر بيوم: بيحفظ الأرقام وبيقفل طلبياته. للمدير بس. بيرجّع رسالة خطأ أو null.
    /// اسم اللي سكّر بيتسجّل من المستخدم الحالي.
    /// </summary>
    public Task<string?> SettleAsync(int driverId, DateTime day, decimal amountReceived, string? notes) =>
        WriteConflicts.RetryAsync(() => SettleOnceAsync(driverId, day, amountReceived, notes));

    private async Task<string?> SettleOnceAsync(int driverId, DateTime day, decimal amountReceived, string? notes)
    {
        if (!await currentUser.IsAdminAsync()) return AppRoles.AdminOnlyMessage;
        var settledBy = await currentUser.GetUserNameAsync() ?? "?";
        var date = day.Date;
        if (amountReceived < 0) return "المبلغ ما بيصير يكون بالسالب.";

        await using var db = await dbFactory.CreateDbContextAsync();

        if (await db.Settlements.AnyAsync(s => s.DriverId == driverId && s.Day == date))
            return "هالدرايفر مسكّر بهاليوم من قبل.";

        if (await db.Settlements.AnyAsync(s => s.DriverId == driverId && s.Day > date))
            return "في تسكير لهالدرايفر بيوم بعد هاليوم. لازم تسكّر الأيام بالترتيب.";

        var orders = await db.Orders.Where(o => o.DriverId == driverId && o.OrderDate == date).ToListAsync();
        var summary = DaySummary.From(orders);
        if (summary.Assigned > 0)
            return $"في {summary.Assigned} طلبية لسا قيد التوصيل. سكّرهم أوّل (وصلت أو رجعت).";

        var previous = await db.Settlements
            .Where(s => s.DriverId == driverId && s.Day < date)
            .OrderByDescending(s => s.Day)
            .Select(s => (decimal?)s.Balance)
            .FirstOrDefaultAsync() ?? 0m;

        var due = summary.Net + previous;

        var settlement = new Settlement
        {
            DriverId = driverId,
            Day = date,
            DeliveredCount = summary.Delivered,
            ReturnedCount = summary.Returned,
            CollectedAmount = summary.DeliveredAmount,
            Commission = summary.DeliveredCommission,
            PreviousBalance = previous,
            AmountDue = due,
            AmountReceived = amountReceived,
            Balance = due - amountReceived,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            SettledAt = DateTime.UtcNow,
            SettledBy = settledBy,
        };
        db.Settlements.Add(settlement);
        db.AuditLog.Add(Audit.Entry(settledBy, AuditActions.Settled, "Settlement", Audit.SettlementId(driverId, date), Numbers(settlement)));

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (!WriteConflicts.IsConflict(ex)) // a conflict is retried, not reported
        {
            // حدا تاني سكّر بنفس اللحظة (الـ index الفريد منع التكرار)
            return "هالدرايفر انسكّر بهاليوم من شي حدا تاني هلّق.";
        }
        return null;
    }

    /// <summary>
    /// فتح تسكير (للمدير): بيمحي التسكير وبيفكّ قفل الطلبيات.
    /// بس آخر تسكير للدرايفر، حتى ما يخرب المدوّر بالأيام اللي بعده.
    /// </summary>
    public Task<string?> ReopenAsync(int driverId, DateTime day) => WriteConflicts.RetryAsync(() => ReopenOnceAsync(driverId, day));

    private async Task<string?> ReopenOnceAsync(int driverId, DateTime day)
    {
        if (!await currentUser.IsAdminAsync()) return AppRoles.AdminOnlyMessage;
        var date = day.Date;
        await using var db = await dbFactory.CreateDbContextAsync();

        var settlement = await db.Settlements.FirstOrDefaultAsync(s => s.DriverId == driverId && s.Day == date);
        if (settlement is null) return null;

        if (await db.Settlements.AnyAsync(s => s.DriverId == driverId && s.Day > date))
            return "في تسكير بعد هاليوم. افتح الأيام اللي بعده أوّل (من الأحدث للأقدم).";

        db.Settlements.Remove(settlement);
        db.AuditLog.Add(Audit.Entry(await currentUser.GetUserNameAsync(), AuditActions.Reopened, "Settlement",
            Audit.SettlementId(driverId, date), Numbers(settlement)));
        await db.SaveChangesAsync();
        return null;
    }

    private static Dictionary<string, object?> Numbers(Settlement s) => new()
    {
        ["deliveredCount"] = s.DeliveredCount,
        ["returnedCount"] = s.ReturnedCount,
        ["collectedAmount"] = s.CollectedAmount,
        ["commission"] = s.Commission,
        ["previousBalance"] = s.PreviousBalance,
        ["amountDue"] = s.AmountDue,
        ["amountReceived"] = s.AmountReceived,
        ["balance"] = s.Balance,
        ["notes"] = s.Notes,
        ["settledBy"] = s.SettledBy,
    };

    /// <summary>هل طلبيات هالدرايفر بهاليوم مقفولة (مسكّرة)؟</summary>
    public static Task<bool> IsLockedAsync(AppDbContext db, int driverId, DateTime day)
    {
        var date = day.Date;
        return db.Settlements.AnyAsync(s => s.DriverId == driverId && s.Day == date);
    }

    /// <summary>الدرايفرية المسكّرين بيوم (لصفحة الطلبيات).</summary>
    public async Task<HashSet<int>> GetSettledDriverIdsAsync(DateTime day)
    {
        var date = day.Date;
        await using var db = await dbFactory.CreateDbContextAsync();
        var ids = await db.Settlements.Where(s => s.Day == date).Select(s => s.DriverId).ToListAsync();
        return ids.ToHashSet();
    }
}
