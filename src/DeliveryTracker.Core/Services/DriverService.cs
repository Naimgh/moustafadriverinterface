using System.Text;
using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace DeliveryTracker.Core.Services;

/// <summary>كل العمليات على الدرايفرية بمكان واحد.</summary>
public class DriverService(IDbContextFactory<AppDbContext> dbFactory, ICurrentUser currentUser)
{
    public async Task<List<Driver>> GetAllAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Drivers.AsNoTracking()
            .OrderByDescending(d => d.IsActive)
            .ThenBy(d => d.Name)
            .ToListAsync();
    }

    /// <summary>
    /// بيضيف درايفر جديد (Id = 0) أو بيعدّل موجود.
    /// بيرجّع رسالة خطأ للمستخدم، أو null إذا الحفظ نجح.
    /// </summary>
    public async Task<string?> SaveAsync(Driver input)
    {
        if (!await currentUser.IsAdminAsync()) return AppRoles.AdminOnlyMessage;
        var name = input.Name.Trim();
        var phone = NormalizePhone(input.Phone);

        if (name.Length == 0) return "الاسم مطلوب.";
        if (phone.Count(char.IsDigit) < 6) return "رقم الهاتف لازم يكون 6 أرقام على الأقل.";
        if (input.CommissionPerOrder is < 0) return "العمولة ما بتصير تكون بالسالب.";

        await using var db = await dbFactory.CreateDbContextAsync();

        var phoneTaken = await db.Drivers.AnyAsync(d => d.Phone == phone && d.Id != input.Id);
        if (phoneTaken) return "في درايفر تاني مسجّل بنفس رقم الهاتف.";

        Driver entity;
        if (input.Id == 0)
        {
            entity = new Driver { CreatedAt = DateTime.UtcNow };
            db.Drivers.Add(entity);
        }
        else
        {
            entity = await db.Drivers.FindAsync(input.Id)
                ?? throw new InvalidOperationException("الدرايفر مش موجود.");
        }

        entity.Name = name;
        entity.Phone = phone;
        entity.Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
        entity.CommissionPerOrder = input.CommissionPerOrder;
        entity.IsActive = input.IsActive;

        await db.SaveChangesAsync();
        return null;
    }

    public async Task SetActiveAsync(int id, bool isActive)
    {
        await currentUser.EnsureAdminAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var driver = await db.Drivers.FindAsync(id);
        if (driver is null) return;
        driver.IsActive = isActive;
        await db.SaveChangesAsync();
    }

    /// <summary>بيرجّع رسالة خطأ إذا ما بينحذف، أو null إذا انحذف.</summary>
    public async Task<string?> DeleteAsync(int id)
    {
        if (!await currentUser.IsAdminAsync()) return AppRoles.AdminOnlyMessage;
        await using var db = await dbFactory.CreateDbContextAsync();
        var driver = await db.Drivers.FindAsync(id);
        if (driver is null) return null;

        if (await db.Orders.AnyAsync(o => o.DriverId == id) || await db.Settlements.AnyAsync(s => s.DriverId == id))
            return $"{driver.Name} عنده طلبيات مسجّلة، ما فيك تحذفه. وقّفه بدالها.";

        db.Drivers.Remove(driver);
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>بيشيل الفراغات والشحطات: "03 123-456" بتصير "03123456". الـ + بالأول بتضل.</summary>
    public static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return string.Empty;

        var trimmed = phone.Trim();
        var sb = new StringBuilder(trimmed.Length);
        if (trimmed.StartsWith('+')) sb.Append('+');
        foreach (var c in trimmed)
        {
            // char.IsDigit بيقبل كمان الأرقام العربية ٠١٢...، منحوّلها لأرقام عادية
            if (char.IsDigit(c)) sb.Append((char)('0' + (int)char.GetNumericValue(c)));
        }
        return sb.ToString();
    }
}
