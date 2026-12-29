using System.Security.Claims;
using DeliveryTracker.Core.Services;
using Microsoft.AspNetCore.Components.Authorization;

namespace DeliveryTracker.Web.Security;

/// <summary>
/// المستخدم الحالي للخدمات: من طلب الـ HTTP (صفحات الدخول والتنزيل)،
/// أو من حالة الدخول بالصفحات التفاعلية (Blazor).
/// </summary>
internal sealed class WebCurrentUser(IHttpContextAccessor http, IServiceProvider services) : ICurrentUser
{
    public async Task<string?> GetUserNameAsync() => (await GetPrincipalAsync()).Identity?.Name;

    public async Task<bool> IsInRoleAsync(string role) => (await GetPrincipalAsync()).IsInRole(role);

    private async Task<ClaimsPrincipal> GetPrincipalAsync()
    {
        var user = http.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated == true) return user;

        var auth = services.GetService<AuthenticationStateProvider>();
        if (auth is null) return new ClaimsPrincipal(new ClaimsIdentity());
        try
        {
            return (await auth.GetAuthenticationStateAsync()).User;
        }
        catch (InvalidOperationException)
        {
            // خارج صفحة Blazor (مثلاً عند تشغيل التطبيق): ما في مستخدم
            return new ClaimsPrincipal(new ClaimsIdentity());
        }
    }
}
