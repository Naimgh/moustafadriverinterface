using DeliveryTracker.Tests.Infrastructure;
using DeliveryTracker.Web.Data.Entities;

namespace DeliveryTracker.Tests.Data;

[Collection(DatabaseCollection.Name)]
public class SettlementServiceTests(TestDatabase database) : DatabaseTest(database)
{
    /// <summary>Day1: 10.00 + 15.50 delivered, 8.00 returned. Default commission 1.50.</summary>
    private async Task<(Driver Driver, Area Area)> SeedDay1Async()
    {
        var driver = await AddDriverAsync();
        var area = await AddAreaAsync();
        await AddOrderAsync(driver, area, Day1, 10.00m, status: OrderStatus.Delivered);
        await AddOrderAsync(driver, area, Day1, 15.50m, status: OrderStatus.Delivered);
        await AddOrderAsync(driver, area, Day1, 8.00m, status: OrderStatus.Returned);
        return (driver, area);
    }

    [Fact]
    public async Task Settling_saves_the_day_numbers_and_the_shortage_to_carry()
    {
        await StartAsync();
        var (driver, _) = await SeedDay1Async();

        Assert.Null(await Settlements.SettleAsync(driver.Id, Day1, 20.00m, "  short  ", "admin"));

        var s = await GetSettlementAsync(driver.Id, Day1);
        Assert.Equal(2, s.DeliveredCount);
        Assert.Equal(1, s.ReturnedCount);
        Assert.Equal(25.50m, s.CollectedAmount);
        Assert.Equal(3.00m, s.Commission);
        Assert.Equal(0m, s.PreviousBalance);
        Assert.Equal(22.50m, s.AmountDue);      // collected − commission + previous
        Assert.Equal(20.00m, s.AmountReceived);
        Assert.Equal(2.50m, s.Balance);         // due − received, carried to the next settlement
        Assert.Equal("short", s.Notes);
        Assert.Equal("admin", s.SettledBy);
    }

    [Fact]
    public async Task Balance_carries_into_the_next_settlement()
    {
        await StartAsync();
        var (driver, area) = await SeedDay1Async();
        Assert.Null(await Settlements.SettleAsync(driver.Id, Day1, 20.00m, null, "admin"));
        await AddOrderAsync(driver, area, Day2, 12.00m, status: OrderStatus.Delivered);

        var row = Assert.Single(await Settlements.GetDayAsync(Day2));
        Assert.Equal(2.50m, row.PreviousBalance);
        Assert.Equal(13.00m, row.Due); // 12.00 − 1.50 + 2.50

        Assert.Null(await Settlements.SettleAsync(driver.Id, Day2, 14.00m, null, "admin"));
        var s = await GetSettlementAsync(driver.Id, Day2);
        Assert.Equal(2.50m, s.PreviousBalance);
        Assert.Equal(13.00m, s.AmountDue);
        Assert.Equal(-1.00m, s.Balance); // paid more than due: the company owes the driver 1.00
    }

    [Fact]
    public async Task Driver_with_a_carried_balance_shows_on_a_day_without_orders()
    {
        await StartAsync();
        var (driver, _) = await SeedDay1Async();
        Assert.Null(await Settlements.SettleAsync(driver.Id, Day1, 20.00m, null, "admin"));

        var row = Assert.Single(await Settlements.GetDayAsync(Day3));
        Assert.Equal(driver.Id, row.DriverId);
        Assert.Equal(0, row.Summary.Total);
        Assert.Equal(2.50m, row.Due);
    }

    [Fact]
    public async Task Driver_with_zero_balance_and_no_orders_is_not_listed()
    {
        await StartAsync();
        var (driver, _) = await SeedDay1Async();
        Assert.Null(await Settlements.SettleAsync(driver.Id, Day1, 22.50m, null, "admin"));

        Assert.Empty(await Settlements.GetDayAsync(Day3));
    }

    [Fact]
    public async Task Cannot_settle_while_orders_are_still_assigned()
    {
        await StartAsync();
        var (driver, area) = await SeedDay1Async();
        await AddOrderAsync(driver, area, Day1, 5m); // still with the driver

        Assert.NotNull(await Settlements.SettleAsync(driver.Id, Day1, 20m, null, "admin"));
        Assert.True((await Settlements.GetDayAsync(Day1)).Single().HasOpenOrders);
    }

    [Fact]
    public async Task Cannot_settle_twice_negative_or_out_of_order()
    {
        await StartAsync();
        var (driver, area) = await SeedDay1Async();
        await AddOrderAsync(driver, area, Day2, 12m, status: OrderStatus.Delivered);

        Assert.NotNull(await Settlements.SettleAsync(driver.Id, Day1, -1m, null, "admin"));

        Assert.Null(await Settlements.SettleAsync(driver.Id, Day2, 10.5m, null, "admin"));
        Assert.NotNull(await Settlements.SettleAsync(driver.Id, Day1, 22.5m, null, "admin")); // a later day is already closed
        Assert.NotNull(await Settlements.SettleAsync(driver.Id, Day2, 10.5m, null, "admin")); // already closed
    }

    [Fact]
    public async Task Only_the_latest_settlement_can_be_reopened_and_reopening_unlocks_orders()
    {
        await StartAsync();
        var (driver, area) = await SeedDay1Async();
        var day2Order = await AddOrderAsync(driver, area, Day2, 12m, status: OrderStatus.Delivered);
        Assert.Null(await Settlements.SettleAsync(driver.Id, Day1, 20m, null, "admin"));
        Assert.Null(await Settlements.SettleAsync(driver.Id, Day2, 13m, null, "admin"));

        var rows = await Settlements.GetDayAsync(Day1);
        Assert.False(rows.Single().CanReopen);
        Assert.True((await Settlements.GetDayAsync(Day2)).Single().CanReopen);

        Assert.NotNull(await Settlements.ReopenAsync(driver.Id, Day1));
        Assert.Null(await Settlements.ReopenAsync(driver.Id, Day2));

        Assert.Null(await Orders.SetStatusAsync(day2Order.Id, OrderStatus.Returned)); // unlocked again
        Assert.Equal(new[] { driver.Id }, await Settlements.GetSettledDriverIdsAsync(Day1));
        Assert.Empty(await Settlements.GetSettledDriverIdsAsync(Day2));
    }

    [Fact]
    public async Task Unsettled_drivers_come_first_then_highest_due()
    {
        await StartAsync();
        var area = await AddAreaAsync();
        var small = await AddDriverAsync("Small", "70000001");
        var big = await AddDriverAsync("Big", "70000002");
        var done = await AddDriverAsync("Done", "70000003");
        await AddOrderAsync(small, area, Day1, 5m, status: OrderStatus.Delivered);
        await AddOrderAsync(big, area, Day1, 50m, status: OrderStatus.Delivered);
        await AddOrderAsync(done, area, Day1, 100m, status: OrderStatus.Delivered);
        Assert.Null(await Settlements.SettleAsync(done.Id, Day1, 98.5m, null, "admin"));

        var order = (await Settlements.GetDayAsync(Day1)).Select(r => r.DriverName).ToList();

        Assert.Equal(new[] { "Big", "Small", "Done" }, order);
    }
}
