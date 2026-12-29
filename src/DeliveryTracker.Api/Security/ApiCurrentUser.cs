using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Api.Security;

/// <summary>المستخدم الحالي من كوكي الدخول بالطلب.</summary>
internal sealed class ApiCurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    public Task<string?> GetUserNameAsync() =>
        Task.FromResult(http.HttpContext?.User.Identity?.IsAuthenticated == true ? http.HttpContext.User.Identity.Name : null);

    public Task<bool> IsInRoleAsync(string role) =>
        Task.FromResult(http.HttpContext?.User.IsInRole(role) == true);
}
