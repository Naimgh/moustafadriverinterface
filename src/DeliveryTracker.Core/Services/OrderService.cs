using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace DeliveryTracker.Core.Services;

/// <summary>ملخّص يوم: العدد بكل حالة والمبالغ.</summary>
public record DaySummary(
    int Total,
    int Assigned,
    int Delivered,
    int Returned,
    decimal DeliveredAmount,
    decimal DeliveredCommission)
{
    /// <summary>الصافي المطلوب من الدرايفرية: المقبوض ناقص عمولتهم.</summary>
    public decimal Net => DeliveredAmount - DeliveredCommission;

    public static DaySummary From(IEnumerable<Order> orders)
    {
        var list = orders as IReadOnlyCollection<Order> ?? orders.ToList();
        var delivered = list.Where(o => o.Status == OrderStatus.Delivered).ToList();
        return new DaySummary(
            list.Count,
            list.Count(o => o.Status == OrderStatus.Assigned),
            delivered.Count,
            list.Count(o => o.Status == OrderStatus.Returned),
            delivered.Sum(o => o.Amount),
            delivered.Sum(o => o.Commission));
    }
}

/// <summary>أسماء الحالات بمكان واحد (الألوان بالواجهة).</summary>
public static class OrderStatusInfo
{
    public static readonly OrderStatus[] All = [OrderStatus.Assigned, OrderStatus.Delivered, OrderStatus.Returned];

    public static string Label(OrderStatus status) => status switch
    {
        OrderStatus.Assigned => "قيد التوصيل",
        OrderStatus.Delivered => "وصلت",
        OrderStatus.Returned => "رجعت",
        _ => status.ToString(),
    };
}

/// <summary>شروط البحث السريع. أي شرط فاضي ما بيتطبّق.</summary>
public class OrderSearchCriteria
{
    /// <summary>هاتف (أو جزء منه)، اسم زبون، أو رقم طلبية.</summary>
    public string? Text { get; set; }
    public int AreaId { get; set; }
    public int DriverId { get; set; }
    public OrderStatus? Status { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Text) && AreaId == 0 && DriverId == 0
        && Status is null && From is null && To is null;
}

/// <param name="Items">أحدث النتائج (لحدّ الـ limit).</param>
/// <param name="TotalCount">كل النتائج اللي بتطابق، حتى لو أكتر من المعروض.</param>
/// <param name="Summary">ملخّص كل النتائج المطابقة (مش بس المعروضة).</param>
public record OrderSearchResult(List<Order> Items, int TotalCount, DaySummary Summary);

/// <summary>كل العمليات على الطلبيات.</summary>
public class OrderService(IDbContextFactory<AppDbContext> dbFactory, SettingsService settingsService, ICurrentUser currentUser)
{
    public async Task<List<Order>> GetForDayAsync(DateTime day)
    {
        var date = day.Date;
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Orders.AsNoTracking()
            .Include(o => o.Driver)
            .Include(o => o.Area)
            .Where(o => o.OrderDate == date)
            .OrderByDescending(o => o.Id)
            .ToListAsync();
    }

    public async Task<DaySummary> GetDaySummaryAsync(DateTime day)
    {
        var date = day.Date;
        await using var db = await dbFactory.CreateDbContextAsync();
        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.OrderDate == date)
            .ToListAsync();
        return DaySummary.From(orders);
    }

    /// <summary>
    /// بحث بكل الأيام. بيرجّع أحدث <paramref name="limit"/> نتيجة، والعدد والملخّص لكل المطابق.
    /// </summary>
    public async Task<OrderSearchResult> SearchAsync(OrderSearchCriteria c, int limit = 200)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var query = db.Orders.AsNoTracking();

        if (c.From is DateTime from) { var f = from.Date; query = query.Where(o => o.OrderDate >= f); }
        if (c.To is DateTime to) { var t = to.Date; query = query.Where(o => o.OrderDate <= t); }
        if (c.AreaId > 0) query = query.Where(o => o.AreaId == c.AreaId);
        if (c.DriverId > 0) query = query.Where(o => o.DriverId == c.DriverId);
        if (c.Status is OrderStatus status) query = query.Where(o => o.Status == status);

        // Lower case on both sides: MySQL already ignores case, PostgreSQL / DSQL does not (P3 spike).
        var text = c.Text?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(text))
        {
            var digits = DriverService.NormalizePhone(text).TrimStart('+');
            if (digits.Length >= 3)
            {
                query = query.Where(o =>
                    o.CustomerPhone.Contains(digits)
                    || (o.CustomerName != null && o.CustomerName.ToLower().Contains(text))
                    || (o.Reference != null && o.Reference.ToLower().Contains(text)));
            }
            else
            {
                query = query.Where(o =>
                    (o.CustomerName != null && o.CustomerName.ToLower().Contains(text))
                    || (o.Reference != null && o.Reference.ToLower().Contains(text)));
            }
        }

        // One pass over the matches with only the columns we need: totals over ALL matches, and the ids of the newest page.
        // Then the page itself by id. (P4: a "contains" search must read every order anyway; doing it once instead of
        // twice, and fetching the page by id, keeps it fast on Aurora DSQL.)
        var matches = await query
            .Select(o => new { o.Id, o.OrderDate, o.Status, o.Amount, o.Commission })
            .ToListAsync();

        var totals = matches.Select(m => new Order { Status = m.Status, Amount = m.Amount, Commission = m.Commission });
        var pageIds = matches
            .OrderByDescending(m => m.OrderDate)
            .ThenByDescending(m => m.Id)
            .Take(limit)
            .Select(m => m.Id)
            .ToList();

        List<Order> items = pageIds.Count == 0
            ? []
            : await db.Orders.AsNoTracking()
                .Include(o => o.Driver)
                .Include(o => o.Area)
                .Where(o => pageIds.Contains(o.Id))
                .OrderByDescending(o => o.OrderDate)
                .ThenByDescending(o => o.Id)
                .ToListAsync();

        return new OrderSearchResult(items, matches.Count, DaySummary.From(totals));
    }

    /// <summary>
    /// بيزيد طلبية (Id = 0) أو بيعدّلها. بيرجّع رسالة خطأ للمستخدم، أو null إذا انحفظت.
    /// بعد إضافة ناجحة، <c>input.Id</c> بيصير رقم الطلبية الجديدة.
    /// بالتعديل: إذا <c>input.Version</c> أكبر من 0 ومش نفس نسخة الطلبية هلّق، بيرجّع <see cref="ConflictMessage"/>.
    /// </summary>
    public Task<string?> SaveAsync(Order input) => WriteConflicts.RetryAsync(() => SaveOnceAsync(input));

    private async Task<string?> SaveOnceAsync(Order input)
    {
        var phone = DriverService.NormalizePhone(input.CustomerPhone);
        if (phone.Count(char.IsDigit) < 6) return "رقم هاتف الزبون لازم يكون 6 أرقام على الأقل.";
        if (input.AreaId <= 0) return "اختار المنطقة.";
        if (input.DriverId <= 0) return "اختار الدرايفر.";
        if (input.Amount < 0) return "المبلغ ما بيصير يكون بالسالب.";

        await using var db = await dbFactory.CreateDbContextAsync();

        var driver = await db.Drivers.FindAsync(input.DriverId);
        if (driver is null) return "الدرايفر مش موجود.";
        if (!await db.Areas.AnyAsync(a => a.Id == input.AreaId)) return "المنطقة مش موجودة.";

        // ما منقبل نزيد أو نعدّل طلبية بيوم مسكّر لهالدرايفر
        if (await SettlementService.IsLockedAsync(db, input.DriverId, input.OrderDate))
            return LockedMessage;

        Order entity;
        bool driverChanged;
        Dictionary<string, object?>? before = null;
        if (input.Id == 0)
        {
            if (!driver.IsActive) return $"{driver.Name} موقوف، ما فيك تعطيه طلبيات.";

            entity = new Order
            {
                CreatedAt = DateTime.UtcNow,
                Status = OrderStatus.Assigned,
            };
            db.Orders.Add(entity);
            driverChanged = true;
        }
        else
        {
            entity = await db.Orders.FindAsync(input.Id)
                ?? throw new InvalidOperationException("الطلبية مش موجودة.");
            if (await SettlementService.IsLockedAsync(db, entity.DriverId, entity.OrderDate))
                return LockedMessage;
            if (input.Version > 0 && input.Version != entity.Version)
                return ConflictMessage;
            before = Audit.Snapshot(entity);
            driverChanged = entity.DriverId != input.DriverId;
            ApplyStatus(entity, input.Status);
        }

        entity.OrderDate = input.OrderDate.Date;
        entity.Reference = Clean(input.Reference);
        entity.CustomerName = Clean(input.CustomerName);
        entity.CustomerPhone = phone;
        entity.AreaId = input.AreaId;
        entity.Address = Clean(input.Address);
        entity.Amount = input.Amount;
        entity.DriverId = input.DriverId;
        entity.Notes = Clean(input.Notes);

        // العمولة بتنحفظ وقت التوزيع، وبتنعاد بس إذا تغيّر الدرايفر
        if (driverChanged)
        {
            var settings = await settingsService.GetAsync();
            entity.Commission = driver.CommissionPerOrder ?? settings.DefaultDeliveryFee;
        }

        var userName = await currentUser.GetUserNameAsync();
        try
        {
            if (before is null)
            {
                // طلبية جديدة: منحتاج رقمها قبل سطر السجل، فالاتنين بنفس الـ transaction
                await using var tx = await db.Database.BeginTransactionAsync();
                await db.SaveChangesAsync();
                db.AuditLog.Add(Audit.Entry(userName, AuditActions.Created, "Order", entity.Id.ToString(), Audit.Snapshot(entity)));
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                input.Id = entity.Id;
            }
            else
            {
                var changes = Audit.Diff(before, Audit.Snapshot(entity));
                if (changes.Count > 0)
                {
                    entity.Version++;
                    db.AuditLog.Add(Audit.Entry(userName, AuditActions.Updated, "Order", entity.Id.ToString(), changes));
                }
                await db.SaveChangesAsync();
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConflictMessage;
        }
        return null;
    }

    /// <summary>
    /// بيرجّع رسالة خطأ (مثلاً اليوم مسكّر) أو null.
    /// إذا <paramref name="expectedVersion"/> موجود ومش نفس نسخة الطلبية هلّق، بيرجّع <see cref="ConflictMessage"/>.
    /// </summary>
    public Task<string?> SetStatusAsync(int id, OrderStatus status, int? expectedVersion = null) =>
        WriteConflicts.RetryAsync(() => SetStatusOnceAsync(id, status, expectedVersion));

    private async Task<string?> SetStatusOnceAsync(int id, OrderStatus status, int? expectedVersion)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var order = await db.Orders.FindAsync(id);
        if (order is null) return "الطلبية مش موجودة.";
        if (await SettlementService.IsLockedAsync(db, order.DriverId, order.OrderDate)) return LockedMessage;
        if (expectedVersion is > 0 && expectedVersion != order.Version) return ConflictMessage;
        if (order.Status == status) return null;

        var old = order.Status;
        ApplyStatus(order, status);
        order.Version++;
        db.AuditLog.Add(Audit.Entry(await currentUser.GetUserNameAsync(), AuditActions.StatusChanged, "Order", id.ToString(),
            new Dictionary<string, object?[]> { ["status"] = [old.ToString(), status.ToString()] }));
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConflictMessage;
        }
        return null;
    }

    /// <summary>بيرجّع رسالة خطأ (مثلاً اليوم مسكّر) أو null.</summary>
    public Task<string?> DeleteAsync(int id) => WriteConflicts.RetryAsync(() => DeleteOnceAsync(id));

    private async Task<string?> DeleteOnceAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var order = await db.Orders.FindAsync(id);
        if (order is null) return null;
        if (await SettlementService.IsLockedAsync(db, order.DriverId, order.OrderDate)) return LockedMessage;
        db.Orders.Remove(order);
        db.AuditLog.Add(Audit.Entry(await currentUser.GetUserNameAsync(), AuditActions.Deleted, "Order", id.ToString(), Audit.Snapshot(order)));
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConflictMessage;
        }
        return null;
    }

    public const string ConflictMessage =
        "حدا تاني عدّل هالطلبية هلّق. حدّث الصفحة وجرّب مرّة تانية.";

    public const string LockedMessage =
        "طلبيات هالدرايفر بهاليوم مسكّرة (انعمل تسكير). المدير بيقدر يفتح التسكير من صفحة التسكير اليومي.";

    private static void ApplyStatus(Order order, OrderStatus status)
    {
        order.Status = status;
        order.DeliveredAt = status == OrderStatus.Delivered
            ? order.DeliveredAt ?? DateTime.UtcNow
            : null;
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
