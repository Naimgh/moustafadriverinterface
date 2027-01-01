using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace DeliveryTracker.Core.Services;

/// <summary>إدارة قائمة المناطق.</summary>
public class AreaService(IDbContextFactory<AppDbContext> dbFactory, ICurrentUser currentUser)
{
    public async Task<List<Area>> GetAllAsync(bool activeOnly = false)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var query = db.Areas.AsNoTracking();
        if (activeOnly) query = query.Where(a => a.IsActive);
        return await query.OrderBy(a => a.Name).ToListAsync();
    }

    /// <summary>بيزيد منطقة (id = 0) أو بيغيّر اسمها. بيرجّع رسالة خطأ أو null.</summary>
    public async Task<string?> SaveAsync(int id, string? name)
    {
        if (!await currentUser.IsAdminAsync()) return AppRoles.AdminOnlyMessage;
        var clean = (name ?? string.Empty).Trim();
        if (clean.Length == 0) return "اسم المنطقة مطلوب.";
        if (clean.Length > 100) return "اسم المنطقة طويل كتير.";

        await using var db = await dbFactory.CreateDbContextAsync();
        if (await db.Areas.AnyAsync(a => a.Name == clean && a.Id != id))
            return $"المنطقة «{clean}» موجودة من قبل.";

        if (id == 0)
        {
            db.Areas.Add(new Area { Name = clean, IsActive = true });
        }
        else
        {
            var area = await db.Areas.FindAsync(id);
            if (area is null) return "المنطقة مش موجودة.";
            area.Name = clean;
        }

        await db.SaveChangesAsync();
        return null;
    }

    public async Task SetActiveAsync(int id, bool isActive)
    {
        await currentUser.EnsureAdminAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var area = await db.Areas.FindAsync(id);
        if (area is null) return;
        area.IsActive = isActive;
        await db.SaveChangesAsync();
    }

    /// <summary>بيرجّع رسالة خطأ إذا ما بتنحذف، أو null إذا انحذفت.</summary>
    public async Task<string?> DeleteAsync(int id)
    {
        if (!await currentUser.IsAdminAsync()) return AppRoles.AdminOnlyMessage;
        await using var db = await dbFactory.CreateDbContextAsync();
        var area = await db.Areas.FindAsync(id);
        if (area is null) return null;

        if (await db.Orders.AnyAsync(o => o.AreaId == id))
            return $"في طلبيات على «{area.Name}»، ما فيك تحذفها. وقّفها بدالها.";

        db.Areas.Remove(area);
        await db.SaveChangesAsync();
        return null;
    }
}
