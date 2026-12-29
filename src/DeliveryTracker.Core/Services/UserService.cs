using Microsoft.Extensions.DependencyInjection;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DeliveryTracker.Core.Services;

/// <summary>سطر مستخدم للعرض بصفحة المستخدمين.</summary>
public record UserRow(string Id, string UserName, string FullName, string Role, bool IsDisabled);

/// <summary>
/// إدارة المستخدمين. كل عملية بتاخد scope جديد حتى ما يضل DbContext قديم عايش مع الصفحة.
/// بيرجّع رسالة خطأ بالعربي أو null إذا العملية نجحت.
/// </summary>
public class UserService(IServiceScopeFactory scopeFactory, ICurrentUser currentUser)
{
    public async Task EnsureRolesAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in AppRoles.All)
        {
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));
        }
    }

    public async Task<bool> AnyUsersAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        return await users.Users.AnyAsync();
    }

    public async Task<List<UserRow>> GetAllAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var list = await users.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync();
        var admins = (await users.GetUsersInRoleAsync(AppRoles.Admin)).Select(u => u.Id).ToHashSet();

        return list.Select(u => new UserRow(
                u.Id,
                u.UserName ?? string.Empty,
                u.FullName,
                admins.Contains(u.Id) ? AppRoles.Admin : AppRoles.Staff,
                IsDisabled(u)))
            .ToList();
    }

    /// <summary>للمدير بس، إلا أوّل مستخدم (المدير) لما النظام فاضي.</summary>
    public async Task<string?> CreateAsync(string? fullName, string? userName, string? password, string role)
    {
        if (await AnyUsersAsync() && !await currentUser.IsAdminAsync()) return AppRoles.AdminOnlyMessage;
        var name = (fullName ?? string.Empty).Trim();
        var login = (userName ?? string.Empty).Trim();
        if (name.Length == 0) return "الاسم الكامل مطلوب.";
        if (name.Length > 100) return "الاسم طويل كتير.";
        if (login.Length < 3) return "اسم المستخدم لازم يكون 3 أحرف على الأقل.";
        if (string.IsNullOrEmpty(password)) return "كلمة السر مطلوبة.";
        if (!AppRoles.All.Contains(role)) return "الصلاحية مش صحيحة.";

        await EnsureRolesAsync();

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var user = new AppUser { UserName = login, FullName = name, LockoutEnabled = true };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded) return Describe(result);

        result = await users.AddToRoleAsync(user, role);
        if (!result.Succeeded)
        {
            await users.DeleteAsync(user);
            return Describe(result);
        }
        return null;
    }

    /// <summary>تعديل الاسم والصلاحية. ما بيقبل يشيل آخر مدير.</summary>
    public async Task<string?> UpdateAsync(string id, string? fullName, string role)
    {
        if (!await currentUser.IsAdminAsync()) return AppRoles.AdminOnlyMessage;
        var name = (fullName ?? string.Empty).Trim();
        if (name.Length == 0) return "الاسم الكامل مطلوب.";
        if (name.Length > 100) return "الاسم طويل كتير.";
        if (!AppRoles.All.Contains(role)) return "الصلاحية مش صحيحة.";

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByIdAsync(id);
        if (user is null) return "المستخدم مش موجود.";

        var isAdmin = await users.IsInRoleAsync(user, AppRoles.Admin);
        var wantsAdmin = role == AppRoles.Admin;

        if (isAdmin && !wantsAdmin && await IsLastActiveAdminAsync(users, user))
            return "هيدا آخر مدير بالنظام، ما فيك تشيل صلاحيته.";

        user.FullName = name;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded) return Describe(result);

        if (isAdmin != wantsAdmin)
        {
            await users.RemoveFromRolesAsync(user, AppRoles.All.Where(r => r != role));
            if (!await users.IsInRoleAsync(user, role))
            {
                result = await users.AddToRoleAsync(user, role);
                if (!result.Succeeded) return Describe(result);
            }
            // حتى الصلاحية الجديدة تمشي: بيطلع من الجلسات المفتوحة وبيرجع يفوت
            await users.UpdateSecurityStampAsync(user);
        }
        return null;
    }

    public async Task<string?> ResetPasswordAsync(string id, string? newPassword)
    {
        if (!await currentUser.IsAdminAsync()) return AppRoles.AdminOnlyMessage;
        if (string.IsNullOrEmpty(newPassword)) return "كلمة السر مطلوبة.";

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByIdAsync(id);
        if (user is null) return "المستخدم مش موجود.";

        // منجرّب كلمة السر الجديدة أوّل، حتى إذا مش مقبولة ما نكون شلنا القديمة
        foreach (var validator in users.PasswordValidators)
        {
            var check = await validator.ValidateAsync(users, user, newPassword);
            if (!check.Succeeded) return Describe(check);
        }

        if (await users.HasPasswordAsync(user))
        {
            var removed = await users.RemovePasswordAsync(user);
            if (!removed.Succeeded) return Describe(removed);
        }
        var added = await users.AddPasswordAsync(user, newPassword);
        if (!added.Succeeded) return Describe(added);

        // بيفكّ القفل إذا كان مقفول من محاولات غلط (بس مش إذا موقوف من المدير)
        if (!IsDisabled(user)) await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        await users.UpdateSecurityStampAsync(user);
        return null;
    }

    /// <summary>إيقاف أو تفعيل حساب. الموقوف ما بيقدر يفوت، وبيطلع من جلساته.</summary>
    public async Task<string?> SetDisabledAsync(string id, bool disabled, string? currentUserId)
    {
        if (!await currentUser.IsAdminAsync()) return AppRoles.AdminOnlyMessage;
        if (disabled && id == currentUserId) return "ما فيك توقّف حسابك إنت.";

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByIdAsync(id);
        if (user is null) return "المستخدم مش موجود.";

        if (disabled && await users.IsInRoleAsync(user, AppRoles.Admin) && await IsLastActiveAdminAsync(users, user))
            return "هيدا آخر مدير فعّال، ما فيك توقّفه.";

        await users.SetLockoutEnabledAsync(user, true);
        await users.SetLockoutEndDateAsync(user, disabled ? DisabledUntil : null);
        await users.UpdateSecurityStampAsync(user);
        return null;
    }

    public async Task<string?> DeleteAsync(string id, string? currentUserId)
    {
        if (!await currentUser.IsAdminAsync()) return AppRoles.AdminOnlyMessage;
        if (id == currentUserId) return "ما فيك تحذف حسابك إنت.";

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByIdAsync(id);
        if (user is null) return null;

        if (await users.IsInRoleAsync(user, AppRoles.Admin) && await IsLastActiveAdminAsync(users, user))
            return "هيدا آخر مدير بالنظام، ما فيك تحذفه.";

        var result = await users.DeleteAsync(user);
        return result.Succeeded ? null : Describe(result);
    }

    /// <summary>
    /// تاريخ بعيد كتير معناه «موقوف من المدير». ما منستعمل DateTimeOffset.MaxValue
    /// لأنو بيطلع برّا حدود عمود datetime بـ MySQL.
    /// </summary>
    private static readonly DateTimeOffset DisabledUntil = new(2999, 12, 31, 0, 0, 0, TimeSpan.Zero);

    /// <summary>موقوف من المدير (مش مقفول مؤقتاً من محاولات غلط).</summary>
    private static bool IsDisabled(AppUser u) =>
        u.LockoutEnd is { } end && end > DateTimeOffset.UtcNow.AddYears(50);

    private static async Task<bool> IsLastActiveAdminAsync(UserManager<AppUser> users, AppUser user)
    {
        var admins = await users.GetUsersInRoleAsync(AppRoles.Admin);
        return !admins.Any(a => a.Id != user.Id && !IsDisabled(a));
    }

    private static string Describe(IdentityResult result) =>
        string.Join(" ", result.Errors.Select(e => e.Description));
}
