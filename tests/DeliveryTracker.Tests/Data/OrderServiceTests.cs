using DeliveryTracker.Tests.Infrastructure;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Tests.Data;

[Collection(DatabaseCollection.Name)]
public class OrderServiceTests(TestDatabase database) : DatabaseTest(database)
{
    [Fact]
    public async Task New_order_is_assigned_with_a_clean_phone_and_the_default_commission()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        var area = await AddAreaAsync();

        var order = await AddOrderAsync(driver, area, Day1, 10m, phone: "71 111-111", customer: "  Ali  ", reference: " R-1 ");

        Assert.Equal(OrderStatus.Assigned, order.Status);
        Assert.Equal("71111111", order.CustomerPhone);
        Assert.Equal("Ali", order.CustomerName);
        Assert.Equal("R-1", order.Reference);
        Assert.Equal(1.50m, order.Commission); // default from settings
        Assert.Equal(Day1, order.OrderDate);
        Assert.Null(order.DeliveredAt);
    }

    [Fact]
    public async Task Driver_own_commission_wins_over_the_default()
    {
        await StartAsync();
        var driver = await AddDriverAsync(commission: 2.25m);
        var order = await AddOrderAsync(driver, await AddAreaAsync(), Day1, 10m);

        Assert.Equal(2.25m, order.Commission);
    }

    [Fact]
    public async Task Commission_is_kept_when_settings_change_and_recalculated_only_when_the_driver_changes()
    {
        await StartAsync();
        var first = await AddDriverAsync("First", "70000001");
        var second = await AddDriverAsync("Second", "70000002", commission: 3m);
        var area = await AddAreaAsync();
        var order = await AddOrderAsync(first, area, Day1, 10m);

        var settings = await Settings.GetAsync();
        settings.DefaultDeliveryFee = 5m;
        await Settings.SaveAsync(settings);

        // Edit without changing the driver: old commission stays
        order.Amount = 12m;
        Assert.Null(await Orders.SaveAsync(order));
        Assert.Equal(1.50m, (await GetOrderAsync(order.Id)).Commission);

        // Move to another driver: commission is taken again (reload first: the edit above made a new version)
        order = await GetOrderAsync(order.Id);
        order.DriverId = second.Id;
        Assert.Null(await Orders.SaveAsync(order));
        Assert.Equal(3m, (await GetOrderAsync(order.Id)).Commission);
    }

    [Theory]
    [InlineData("12345")]   // fewer than 6 digits
    [InlineData("")]
    public async Task Short_customer_phone_is_rejected(string phone)
    {
        await StartAsync();
        var error = await Orders.SaveAsync(new Order
        {
            OrderDate = Day1, DriverId = (await AddDriverAsync()).Id, AreaId = (await AddAreaAsync()).Id,
            CustomerPhone = phone, Amount = 1m,
        });
        Assert.NotNull(error);
    }

    [Fact]
    public async Task Missing_area_driver_or_negative_amount_is_rejected()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        var area = await AddAreaAsync();

        Assert.NotNull(await Orders.SaveAsync(new Order { OrderDate = Day1, DriverId = driver.Id, AreaId = 0, CustomerPhone = "71111111" }));
        Assert.NotNull(await Orders.SaveAsync(new Order { OrderDate = Day1, DriverId = 0, AreaId = area.Id, CustomerPhone = "71111111" }));
        Assert.NotNull(await Orders.SaveAsync(new Order { OrderDate = Day1, DriverId = driver.Id, AreaId = area.Id, CustomerPhone = "71111111", Amount = -1m }));
    }

    [Fact]
    public async Task Inactive_driver_cannot_get_new_orders()
    {
        await StartAsync();
        var driver = await AddDriverAsync(active: false);
        var error = await Orders.SaveAsync(new Order
        {
            OrderDate = Day1, DriverId = driver.Id, AreaId = (await AddAreaAsync()).Id, CustomerPhone = "71111111",
        });
        Assert.NotNull(error);
    }

    [Fact]
    public async Task Delivered_sets_the_delivery_time_and_going_back_clears_it()
    {
        await StartAsync();
        var order = await AddOrderAsync(await AddDriverAsync(), await AddAreaAsync(), Day1, 10m);

        Assert.Null(await Orders.SetStatusAsync(order.Id, OrderStatus.Delivered));
        var delivered = await GetOrderAsync(order.Id);
        Assert.NotNull(delivered.DeliveredAt);

        // Today any status can move to any other status (kept for parity)
        Assert.Null(await Orders.SetStatusAsync(order.Id, OrderStatus.Returned));
        Assert.Null((await GetOrderAsync(order.Id)).DeliveredAt);

        Assert.Null(await Orders.SetStatusAsync(order.Id, OrderStatus.Assigned));
        Assert.Equal(OrderStatus.Assigned, (await GetOrderAsync(order.Id)).Status);
    }

    [Fact]
    public async Task Orders_of_a_settled_driver_day_are_locked()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        var area = await AddAreaAsync();
        var order = await AddOrderAsync(driver, area, Day1, 10m, status: OrderStatus.Delivered);
        Assert.Null(await Settlements.SettleAsync(driver.Id, Day1, 8.5m, null));

        Assert.Equal(OrderService.LockedMessage, await Orders.SetStatusAsync(order.Id, OrderStatus.Returned));
        Assert.Equal(OrderService.LockedMessage, await Orders.DeleteAsync(order.Id));
        order.Amount = 99m;
        Assert.Equal(OrderService.LockedMessage, await Orders.SaveAsync(order));

        var extra = new Order { OrderDate = Day1, DriverId = driver.Id, AreaId = area.Id, CustomerPhone = "71111112", Amount = 1m };
        Assert.Equal(OrderService.LockedMessage, await Orders.SaveAsync(extra));

        // Another day of the same driver is not locked
        await AddOrderAsync(driver, area, Day2, 5m);
    }

    [Fact]
    public async Task Delete_removes_an_open_order()
    {
        await StartAsync();
        var order = await AddOrderAsync(await AddDriverAsync(), await AddAreaAsync(), Day1, 10m);

        Assert.Null(await Orders.DeleteAsync(order.Id));
        Assert.Empty(await Orders.GetForDayAsync(Day1));
    }

    [Fact]
    public async Task Day_list_and_summary_cover_only_that_day()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        var area = await AddAreaAsync();
        await AddOrderAsync(driver, area, Day1, 10m, status: OrderStatus.Delivered);
        await AddOrderAsync(driver, area, Day1, 5m, status: OrderStatus.Returned);
        await AddOrderAsync(driver, area, Day2, 7m);

        var list = await Orders.GetForDayAsync(Day1);
        var summary = await Orders.GetDaySummaryAsync(Day1);

        Assert.Equal(2, list.Count);
        Assert.All(list, o => Assert.NotNull(o.Driver));
        Assert.Equal(2, summary.Total);
        Assert.Equal(10m, summary.DeliveredAmount);
        Assert.Equal(8.5m, summary.Net);
    }

    [Fact]
    public async Task Search_finds_by_phone_part_name_part_or_reference_across_days()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        var area = await AddAreaAsync();
        await AddOrderAsync(driver, area, Day1, 10m, phone: "71234567", customer: "Ali Test", reference: "100231");
        await AddOrderAsync(driver, area, Day2, 20m, phone: "76999888", customer: "Sara Demo", reference: "100232");

        Assert.Single((await Orders.SearchAsync(new OrderSearchCriteria { Text = "2345" })).Items);
        Assert.Single((await Orders.SearchAsync(new OrderSearchCriteria { Text = "Sara" })).Items);
        Assert.Single((await Orders.SearchAsync(new OrderSearchCriteria { Text = "100232" })).Items);

        // MySQL compares text case-insensitively. The PostgreSQL/DSQL version must keep this (ILIKE).
        Assert.Single((await Orders.SearchAsync(new OrderSearchCriteria { Text = "ali test" })).Items);
    }

    [Fact]
    public async Task Search_filters_combine_and_totals_cover_all_matches_not_just_the_shown_ones()
    {
        await StartAsync();
        var d1 = await AddDriverAsync("First", "70000001");
        var d2 = await AddDriverAsync("Second", "70000002");
        var hamra = await AddAreaAsync("Hamra");
        var verdun = await AddAreaAsync("Verdun");
        await AddOrderAsync(d1, hamra, Day1, 10m, status: OrderStatus.Delivered);
        await AddOrderAsync(d1, hamra, Day2, 20m, status: OrderStatus.Delivered);
        await AddOrderAsync(d1, hamra, Day3, 30m, status: OrderStatus.Delivered);
        await AddOrderAsync(d1, verdun, Day2, 40m, status: OrderStatus.Delivered);
        await AddOrderAsync(d2, hamra, Day2, 50m, status: OrderStatus.Returned);

        var result = await Orders.SearchAsync(
            new OrderSearchCriteria { DriverId = d1.Id, AreaId = hamra.Id, Status = OrderStatus.Delivered }, limit: 2);

        Assert.Equal(3, result.TotalCount);
        Assert.Equal(2, result.Items.Count);
        Assert.Equal(Day3, result.Items[0].OrderDate); // newest first
        Assert.Equal(60m, result.Summary.DeliveredAmount);

        var range = await Orders.SearchAsync(new OrderSearchCriteria { From = Day2, To = Day2 });
        Assert.Equal(3, range.TotalCount);
    }
}
