using DeliveryTracker.Tests.Infrastructure;
using DeliveryTracker.Core.Data.Entities;

namespace DeliveryTracker.Tests.Data;

[Collection(DatabaseCollection.Name)]
public class DriverAreaSettingsTests(TestDatabase database) : DatabaseTest(database)
{
    [Fact]
    public async Task Driver_needs_a_name_a_6_digit_phone_and_no_negative_commission()
    {
        await StartAsync();
        Assert.NotNull(await Drivers.SaveAsync(new Driver { Name = " ", Phone = "70000001" }));
        Assert.NotNull(await Drivers.SaveAsync(new Driver { Name = "A", Phone = "12345" }));
        Assert.NotNull(await Drivers.SaveAsync(new Driver { Name = "A", Phone = "70000001", CommissionPerOrder = -1m }));
    }

    [Fact]
    public async Task Two_drivers_cannot_share_a_phone_even_written_differently()
    {
        await StartAsync();
        await AddDriverAsync("First", "70 000 001");
        Assert.NotNull(await Drivers.SaveAsync(new Driver { Name = "Second", Phone = "70-000-001" }));
    }

    [Fact]
    public async Task Driver_with_orders_cannot_be_deleted_but_can_be_stopped()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        await AddOrderAsync(driver, await AddAreaAsync(), Day1, 1m);

        Assert.NotNull(await Drivers.DeleteAsync(driver.Id));
        await Drivers.SetActiveAsync(driver.Id, false);
        Assert.False((await Drivers.GetAllAsync()).Single().IsActive);
    }

    [Fact]
    public async Task Driver_without_history_can_be_deleted()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        Assert.Null(await Drivers.DeleteAsync(driver.Id));
        Assert.Empty(await Drivers.GetAllAsync());
    }

    [Fact]
    public async Task Area_names_are_unique_and_required()
    {
        await StartAsync();
        await AddAreaAsync("Hamra");
        Assert.NotNull(await Areas.SaveAsync(0, "Hamra"));
        Assert.NotNull(await Areas.SaveAsync(0, "  "));
        Assert.NotNull(await Areas.SaveAsync(0, new string('x', 101)));
    }

    [Fact]
    public async Task Area_with_orders_cannot_be_deleted_and_inactive_areas_are_filtered()
    {
        await StartAsync();
        var area = await AddAreaAsync("Hamra");
        await AddAreaAsync("Verdun");
        await AddOrderAsync(await AddDriverAsync(), area, Day1, 1m);

        Assert.NotNull(await Areas.DeleteAsync(area.Id));
        await Areas.SetActiveAsync(area.Id, false);
        Assert.Equal(new[] { "Verdun" }, (await Areas.GetAllAsync(activeOnly: true)).Select(a => a.Name));
        Assert.Equal(2, (await Areas.GetAllAsync()).Count);
    }

    [Fact]
    public async Task Settings_round_trip_and_use_defaults_for_missing_values()
    {
        await StartAsync();
        var settings = await Settings.GetAsync();
        Assert.Equal(1.5m, settings.DefaultDeliveryFee);
        Assert.Equal("Asia/Beirut", settings.TimeZone); // not stored yet: default

        settings.CompanyName = "  Test Co ";
        settings.CurrencyCode = "lbp";
        settings.DefaultDeliveryFee = 2.75m;
        settings.TimeZone = "Asia/Beirut";
        await Settings.SaveAsync(settings);

        var saved = await Settings.GetAsync();
        Assert.Equal("Test Co", saved.CompanyName);
        Assert.Equal("LBP", saved.CurrencyCode);
        Assert.Equal(2.75m, saved.DefaultDeliveryFee);
    }
}
