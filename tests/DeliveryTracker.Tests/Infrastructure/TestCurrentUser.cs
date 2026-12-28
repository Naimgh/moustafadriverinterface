using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Tests.Infrastructure;

/// <summary>A user that tests can switch between Admin and Staff.</summary>
public sealed class TestCurrentUser : ICurrentUser
{
    public string? UserName { get; set; } = "admin";

    public HashSet<string> Roles { get; } = [AppRoles.Admin];

    public void BecomeStaff(string name = "staff")
    {
        UserName = name;
        Roles.Clear();
        Roles.Add(AppRoles.Staff);
    }

    public Task<string?> GetUserNameAsync() => Task.FromResult(UserName);

    public Task<bool> IsInRoleAsync(string role) => Task.FromResult(Roles.Contains(role));
}
