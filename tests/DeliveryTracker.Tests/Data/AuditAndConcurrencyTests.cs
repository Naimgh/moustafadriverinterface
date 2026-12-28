using System.Text.Json;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using DeliveryTracker.Tests.Infrastructure;

namespace DeliveryTracker.Tests.Data;

/// <summary>P2 part 2 (D6): order versions against lost updates, and the audit trail.</summary>
[Collection(DatabaseCollection.Name)]
public class AuditAndConcurrencyTests(TestDatabase database) : DatabaseTest(database)
{
    [Fact]
    public async Task New_order_starts_at_version_1_and_gets_its_id_back()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        var area = await AddAreaAsync();
        var input = new Order { OrderDate = Day1, DriverId = driver.Id, AreaId = area.Id, CustomerPhone = "71111111", Amount = 1m };

        Assert.Null(await Orders.SaveAsync(input));

        Assert.True(input.Id > 0);
        Assert.Equal(1, (await GetOrderAsync(input.Id)).Version);
    }

    [Fact]
    public async Task Editing_with_an_old_version_is_refused_instead_of_overwriting()
    {
        await StartAsync();
        var order = await AddOrderAsync(await AddDriverAsync(), await AddAreaAsync(), Day1, 10m);
        var mine = await GetOrderAsync(order.Id);    // version 1
        var theirs = await GetOrderAsync(order.Id);  // version 1, opened by someone else

        theirs.Amount = 11m;
        Assert.Null(await Orders.SaveAsync(theirs)); // version → 2

        mine.Amount = 99m;
        Assert.Equal(OrderService.ConflictMessage, await Orders.SaveAsync(mine));
        Assert.Equal(11m, (await GetOrderAsync(order.Id)).Amount);

        var fresh = await GetOrderAsync(order.Id);
        fresh.Amount = 12m;
        Assert.Null(await Orders.SaveAsync(fresh));
        Assert.Equal(3, (await GetOrderAsync(order.Id)).Version);

        fresh.Version = 0; // 0 = don't check (old callers)
        fresh.Amount = 13m;
        Assert.Null(await Orders.SaveAsync(fresh));
    }

    [Fact]
    public async Task Saving_without_changes_keeps_the_version()
    {
        await StartAsync();
        var order = await AddOrderAsync(await AddDriverAsync(), await AddAreaAsync(), Day1, 10m);
        Assert.Null(await Orders.SaveAsync(await GetOrderAsync(order.Id)));
        Assert.Equal(1, (await GetOrderAsync(order.Id)).Version);
    }

    [Fact]
    public async Task Status_change_with_an_old_version_is_refused()
    {
        await StartAsync();
        var order = await AddOrderAsync(await AddDriverAsync(), await AddAreaAsync(), Day1, 10m);

        Assert.Null(await Orders.SetStatusAsync(order.Id, OrderStatus.Delivered, expectedVersion: 1));
        Assert.Equal(OrderService.ConflictMessage, await Orders.SetStatusAsync(order.Id, OrderStatus.Returned, expectedVersion: 1));
        Assert.Null(await Orders.SetStatusAsync(order.Id, OrderStatus.Returned, expectedVersion: 2));
        Assert.Equal(3, (await GetOrderAsync(order.Id)).Version);
    }

    [Fact]
    public async Task Every_order_change_is_in_the_audit_log_with_who_did_it()
    {
        await StartAsync();
        User.UserName = "naim";
        var order = await AddOrderAsync(await AddDriverAsync(), await AddAreaAsync(), Day1, 10m);

        var edit = await GetOrderAsync(order.Id);
        edit.Amount = 12.5m;
        Assert.Null(await Orders.SaveAsync(edit));
        Assert.Null(await Orders.SetStatusAsync(order.Id, OrderStatus.Delivered));
        Assert.Null(await Orders.DeleteAsync(order.Id));

        var log = await AuditLog.GetAsync("Order", order.Id.ToString(), null, null);

        Assert.Equal(
            new[] { AuditActions.Deleted, AuditActions.StatusChanged, AuditActions.Updated, AuditActions.Created },
            log.Select(a => a.Action));
        Assert.All(log, a => Assert.Equal("naim", a.UserName));

        var changes = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(log[2].Changes!)!;
        Assert.Equal(new[] { "amount" }, changes.Keys);
        Assert.Equal(10m, changes["amount"][0].GetDecimal());
        Assert.Equal(12.5m, changes["amount"][1].GetDecimal());
    }

    [Fact]
    public async Task Closing_and_reopening_a_day_is_audited()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        await AddOrderAsync(driver, await AddAreaAsync(), Day1, 10m, status: OrderStatus.Delivered);

        Assert.Null(await Settlements.SettleAsync(driver.Id, Day1, 8m, "short"));
        Assert.Null(await Settlements.ReopenAsync(driver.Id, Day1));

        var log = await AuditLog.GetAsync("Settlement", $"{driver.Id}/2026-01-10", null, null);
        Assert.Equal(new[] { AuditActions.Reopened, AuditActions.Settled }, log.Select(a => a.Action));
        var numbers = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(log[1].Changes!)!;
        Assert.Equal(0.5m, numbers["balance"].GetDecimal());
        Assert.Equal("short", numbers["notes"].GetString());
    }

    [Fact]
    public async Task Only_admins_can_read_the_audit_log()
    {
        await StartAsync();
        User.BecomeStaff();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => AuditLog.GetAsync(null, null, null, null));
    }
}
