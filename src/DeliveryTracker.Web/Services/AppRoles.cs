namespace DeliveryTracker.Web.Services;

/// <summary>الصلاحيات بالنظام.</summary>
public static class AppRoles
{
    /// <summary>مدير: كل شي، مع الدرايفرية والإعدادات والمستخدمين.</summary>
    public const string Admin = "Admin";

    /// <summary>موظف: الرئيسية، الطلبيات، البحث، والتسكير.</summary>
    public const string Staff = "Staff";

    public static readonly string[] All = [Admin, Staff];

    public static string Label(string? role) => role switch
    {
        Admin => "مدير",
        Staff => "موظف",
        _ => "—",
    };
}
