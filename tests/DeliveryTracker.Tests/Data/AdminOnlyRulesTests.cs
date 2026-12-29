using DeliveryTracker.Tests.Infrastructure;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Tests.Data;

/// <summary>
/// Admin-only actions are refused by the services themselves, not only hidden in the screens (P1).
/// Staff keep everything they can do today: orders, search, import, viewing settlements.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class AdminOnlyRulesTests(TestDatabase database) : DatabaseTest(database)
{
    [Fact]
    public async Task Staff_cannot_close_or_reopen_a_day()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        await AddOrderAsync(driver, await AddAreaAsync(), Day1, 10m, status: OrderStatus.Delivered);
        Assert.Null(await Settlements.SettleAsync(driver.Id, Day1, 8.5m, null)); // as admin

        User.BecomeStaff();

        Assert.Equal(AppRoles.AdminOnlyMessage, await Settlements.ReopenAsync(driver.Id, Day1));
        Assert.Equal(AppRoles.AdminOnlyMessage, await Settlements.SettleAsync(driver.Id, Day2, 0m, null));
        Assert.Single(await Settlements.GetDayAsync(Day1)); // still settled, and staff can view it
    }

    [Fact]
    public async Task Settlement_records_who_closed_it()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        await AddOrderAsync(driver, await AddAreaAsync(), Day1, 10m, status: OrderStatus.Delivered);
        User.UserName = "naim";

        Assert.Null(await Settlements.SettleAsync(driver.Id, Day1, 8.5m, null));
        Assert.Equal("naim", (await GetSettlementAsync(driver.Id, Day1)).SettledBy);
    }

    [Fact]
    public async Task Staff_cannot_change_drivers_areas_or_settings()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        var area = await AddAreaAsync();
        User.BecomeStaff();

        Assert.Equal(AppRoles.AdminOnlyMessage, await Drivers.SaveAsync(new Driver { Name = "New", Phone = "70000009" }));
        Assert.Equal(AppRoles.AdminOnlyMessage, await Drivers.DeleteAsync(driver.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Drivers.SetActiveAsync(driver.Id, false));

        Assert.Equal(AppRoles.AdminOnlyMessage, await Areas.SaveAsync(0, "New area")); // also blocks new areas from the PDF import
        Assert.Equal(AppRoles.AdminOnlyMessage, await Areas.DeleteAsync(area.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Areas.SetActiveAsync(area.Id, false));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Settings.SaveAsync(await Settings.GetAsync()));

        Assert.Single(await Drivers.GetAllAsync()); // reading is still allowed
        Assert.True((await Drivers.GetAllAsync()).Single().IsActive);
    }

    [Fact]
    public async Task Staff_can_still_work_with_orders_and_import()
    {
        await StartAsync();
        var driver = await AddDriverAsync("Mostafa", "70000001");
        var area = await AddAreaAsync();
        User.BecomeStaff();

        var order = await AddOrderAsync(driver, area, Day1, 10m);
        Assert.Null(await Orders.SetStatusAsync(order.Id, OrderStatus.Delivered));
        Assert.Single((await Orders.SearchAsync(new OrderSearchCriteria { Text = "71111111" })).Items);

        await Import.RememberAsync(ImportAlias.DriverKind, "mostafa jnub", driver.Id);
        Assert.Equal(driver.Id, (await Import.MatchDriversAsync(["mostafa jnub"]))["mostafa jnub"]);
        Assert.Null(await Orders.DeleteAsync(order.Id));
    }
}
