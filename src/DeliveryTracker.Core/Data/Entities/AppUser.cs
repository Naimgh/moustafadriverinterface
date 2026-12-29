using Microsoft.AspNetCore.Identity;

namespace DeliveryTracker.Core.Data.Entities;

/// <summary>مستخدم بيفوت عالنظام (مدير أو موظف). اسم المستخدم وكلمة السر من Identity.</summary>
public class AppUser : IdentityUser
{
    /// <summary>الاسم الكامل اللي بيطلع بالواجهة.</summary>
    public string FullName { get; set; } = string.Empty;
}
