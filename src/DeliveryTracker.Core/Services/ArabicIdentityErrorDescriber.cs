using Microsoft.AspNetCore.Identity;

namespace DeliveryTracker.Core.Services;

/// <summary>رسائل أخطاء Identity بالعربي (اللي ممكن تطلع مع إعداداتنا).</summary>
public class ArabicIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() =>
        new() { Code = nameof(DefaultError), Description = "صار خطأ غير متوقّع." };

    public override IdentityError DuplicateUserName(string userName) =>
        new() { Code = nameof(DuplicateUserName), Description = $"اسم المستخدم «{userName}» مأخوذ." };

    public override IdentityError InvalidUserName(string? userName) =>
        new() { Code = nameof(InvalidUserName), Description = "اسم المستخدم لازم يكون بالأحرف الإنكليزية والأرقام بس (مسموح . _ -)." };

    public override IdentityError PasswordTooShort(int length) =>
        new() { Code = nameof(PasswordTooShort), Description = $"كلمة السر لازم تكون {length} أحرف على الأقل." };

    public override IdentityError PasswordMismatch() =>
        new() { Code = nameof(PasswordMismatch), Description = "كلمة السر غلط." };

    public override IdentityError UserAlreadyInRole(string role) =>
        new() { Code = nameof(UserAlreadyInRole), Description = "المستخدم عنده هالصلاحية من قبل." };
}
