namespace DeliveryTracker.Core.Services;

/// <summary>الصلاحيات بالنظام.</summary>
public static class AppRoles
{
    /// <summary>مدير: كل شي، مع الدرايفرية والإعدادات والمستخدمين.</summary>
    public const string Admin = "Admin";

    /// <summary>موظف: الرئيسية، الطلبيات، البحث، والتسكير.</summary>
    public const string Staff = "Staff";

    public static readonly string[] All = [Admin, Staff];

    /// <summary>الرسالة لما موظف يحاول يعمل عملية للمدير بس.</summary>
    public const string AdminOnlyMessage = "هالعملية للمدير بس.";

    public static string Label(string? role) => role switch
    {
        Admin => "مدير",
        Staff => "موظف",
        _ => "—",
    };
}
