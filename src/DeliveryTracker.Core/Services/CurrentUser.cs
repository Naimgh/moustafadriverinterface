namespace DeliveryTracker.Core.Services;

/// <summary>
/// مين المستخدم اللي عم يعمل العملية. الخدمات بتتأكّد منه بنفسها،
/// حتى لو الواجهة خبّت الزر (الحماية مش بس بالشاشة).
/// </summary>
public interface ICurrentUser
{
    Task<string?> GetUserNameAsync();

    Task<bool> IsInRoleAsync(string role);
}

public static class CurrentUserExtensions
{
    public static Task<bool> IsAdminAsync(this ICurrentUser user) => user.IsInRoleAsync(AppRoles.Admin);

    /// <summary>للعمليات اللي ما بترجّع رسالة: بيرمي استثناء إذا المستخدم مش مدير.</summary>
    public static async Task EnsureAdminAsync(this ICurrentUser user)
    {
        if (!await user.IsAdminAsync())
            throw new UnauthorizedAccessException(AppRoles.AdminOnlyMessage);
    }
}
