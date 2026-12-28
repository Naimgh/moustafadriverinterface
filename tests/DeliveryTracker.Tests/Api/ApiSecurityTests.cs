using System.Net.Http.Json;
using DeliveryTracker.Api;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using DeliveryTracker.Tests.Infrastructure;

namespace DeliveryTracker.Tests.Api;

[Collection(DatabaseCollection.Name)]
public class ApiSecurityTests(TestDatabase database) : ApiTest(database)
{
    [Fact]
    public async Task Anonymous_users_only_reach_login_setup_and_health()
    {
        await StartAsync();
        var client = await NewClientAsync();

        Assert.Equal(401, (int)(await client.GetAsync("/api/v1/orders")).StatusCode);
        Assert.Equal(401, (int)(await client.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(401, (int)(await client.GetAsync("/api/v1/settlements/export")).StatusCode);
        Assert.True((await client.GetAsync("/health")).IsSuccessStatusCode);
        Assert.True((await GetAsync<SetupStatusDto>(client, "/api/v1/auth/setup-status")).NeedsSetup);
    }

    [Fact]
    public async Task First_admin_setup_works_once_and_signs_in()
    {
        await StartAsync();
        var admin = await AdminAsync();

        var me = await GetAsync<MeDto>(admin, "/api/v1/me");
        Assert.Equal("admin", me.UserName);
        Assert.True(me.IsAdmin);
        Assert.Equal("USD", me.Settings.CurrencyCode);

        var other = await NewClientAsync();
        await ProblemAsync(await other.PostAsJsonAsync("/api/v1/auth/setup", new SetupInput("X", "hacker", "secret9"), Json), 409);
        Assert.False((await GetAsync<SetupStatusDto>(other, "/api/v1/auth/setup-status")).NeedsSetup);
    }

    [Fact]
    public async Task Wrong_password_is_401_and_logout_ends_the_session()
    {
        await StartAsync();
        var admin = await AdminAsync();

        var client = await NewClientAsync();
        var problem = await ProblemAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new LoginInput("admin", "wrong!", false), Json), 401);
        Assert.False(string.IsNullOrEmpty(problem.Detail));

        await Ok(await admin.PostAsync("/api/v1/auth/logout", null));
        Assert.Equal(401, (int)(await admin.GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    public async Task Changes_without_the_anti_forgery_header_are_refused()
    {
        await StartAsync();
        var admin = await AdminAsync();

        admin.DefaultRequestHeaders.Remove(XsrfHeader);
        await ProblemAsync(await admin.PostAsJsonAsync("/api/v1/areas", new NameInput("Hamra"), Json), 400);
        Assert.Empty(await GetAsync<List<AreaDto>>(admin, "/api/v1/areas")); // reading still works

        await RefreshXsrfAsync(admin);
        await Ok(await admin.PostAsJsonAsync("/api/v1/areas", new NameInput("Hamra"), Json));
    }

    [Fact]
    public async Task Staff_get_403_on_admin_actions_and_can_still_work_with_orders()
    {
        await StartAsync();
        var admin = await AdminAsync();
        var (areaId, driverId) = await SeedAsync(admin);
        var staff = await StaffAsync(admin);

        Assert.False((await GetAsync<MeDto>(staff, "/api/v1/me")).IsAdmin);

        Assert.Equal(403, (int)(await staff.PostAsJsonAsync("/api/v1/drivers", new DriverInput("X", "70000002", null, null), Json)).StatusCode);
        Assert.Equal(403, (int)(await staff.PostAsJsonAsync("/api/v1/areas", new NameInput("Verdun"), Json)).StatusCode);
        Assert.Equal(403, (int)(await staff.PutAsJsonAsync("/api/v1/settings", new SettingsDto("X", "USD", "$", 1m, "Asia/Beirut"), Json)).StatusCode);
        Assert.Equal(403, (int)(await staff.GetAsync("/api/v1/users")).StatusCode);
        Assert.Equal(403, (int)(await staff.PostAsJsonAsync("/api/v1/settlements", new SettleInput(driverId, DateOnly.Parse(Day1), 0m, null), Json)).StatusCode);
        Assert.Equal(403, (int)(await staff.DeleteAsync($"/api/v1/settlements/{driverId}/{Day1}")).StatusCode);

        // Staff can read lists and work with orders
        Assert.Single(await GetAsync<List<DriverDto>>(staff, "/api/v1/drivers"));
        await Ok(await staff.PostAsJsonAsync("/api/v1/orders", NewOrder(areaId, driverId), Json));
        var orders = await GetAsync<List<OrderDto>>(staff, $"/api/v1/orders?date={Day1}");
        Assert.Equal(OrderStatus.Assigned, Assert.Single(orders).Status);
        Assert.Single(await GetAsync<List<SettlementRowDto>>(staff, $"/api/v1/settlements?date={Day1}"));
    }

    [Fact]
    public async Task Admin_can_manage_users_but_not_remove_the_last_admin()
    {
        await StartAsync();
        var admin = await AdminAsync();
        await StaffAsync(admin);

        var users = await GetAsync<List<UserRow>>(admin, "/api/v1/users");
        Assert.Equal(2, users.Count);
        var me = users.Single(u => u.UserName == "admin");

        await ProblemAsync(await admin.PutAsJsonAsync($"/api/v1/users/{me.Id}", new UpdateUserInput("Admin User", AppRoles.Staff), Json), 400);
        var staff = users.Single(u => u.UserName == "staff");
        await Ok(await admin.PatchAsJsonAsync($"/api/v1/users/{staff.Id}/disabled", new DisabledInput(true), Json));

        var client = await NewClientAsync();
        await ProblemAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new LoginInput("staff", "secret2", false), Json), 401);
    }
}
