using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Tests.Unit;

public class DaySummaryTests
{
    private static Order O(OrderStatus status, decimal amount, decimal commission) =>
        new() { Status = status, Amount = amount, Commission = commission };

    [Fact]
    public void Only_delivered_orders_count_for_money()
    {
        var summary = DaySummary.From(
        [
            O(OrderStatus.Delivered, 10.00m, 1.50m),
            O(OrderStatus.Delivered, 15.50m, 1.50m),
            O(OrderStatus.Returned, 8.00m, 1.50m),
            O(OrderStatus.Assigned, 20.00m, 1.50m),
        ]);

        Assert.Equal(4, summary.Total);
        Assert.Equal(1, summary.Assigned);
        Assert.Equal(2, summary.Delivered);
        Assert.Equal(1, summary.Returned);
        Assert.Equal(25.50m, summary.DeliveredAmount);
        Assert.Equal(3.00m, summary.DeliveredCommission);
        Assert.Equal(22.50m, summary.Net); // collected minus commission
    }

    [Fact]
    public void Empty_day_is_all_zero()
    {
        var summary = DaySummary.From([]);
        Assert.Equal(0, summary.Total);
        Assert.Equal(0m, summary.Net);
    }

    [Fact]
    public void Settlement_row_due_is_day_net_plus_carried_balance_when_not_settled()
    {
        var summary = DaySummary.From([O(OrderStatus.Delivered, 12.00m, 1.50m)]);
        var row = new SettlementRow(1, "D", "1", summary, PreviousBalance: 2.50m, Settled: null, CanReopen: false);

        Assert.False(row.IsSettled);
        Assert.False(row.HasOpenOrders);
        Assert.Equal(10.50m, row.DayNet);
        Assert.Equal(2.50m, row.Carried);
        Assert.Equal(13.00m, row.Due);
    }

    [Fact]
    public void Settlement_row_uses_saved_numbers_once_settled()
    {
        var summary = DaySummary.From([O(OrderStatus.Delivered, 99.00m, 1.00m)]); // ignored once settled
        var saved = new Settlement { CollectedAmount = 12m, Commission = 1.5m, PreviousBalance = 2.5m, AmountDue = 13m };
        var row = new SettlementRow(1, "D", "1", summary, PreviousBalance: 0m, Settled: saved, CanReopen: true);

        Assert.Equal(10.50m, row.DayNet);
        Assert.Equal(2.50m, row.Carried);
        Assert.Equal(13.00m, row.Due);
    }
}
