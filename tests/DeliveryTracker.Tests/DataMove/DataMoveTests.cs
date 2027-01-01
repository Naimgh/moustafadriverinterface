using DeliveryTracker.DataMove;
using DeliveryTracker.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;

namespace DeliveryTracker.Tests.DataMove;

/// <summary>
/// P6: the data mover between two MySQL test databases (the MySQL ⇄ DSQL rehearsal runs in the migration-rehearsal
/// workflow). Uses two extra databases named after the test database, so their names hold "test" as well.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class DataMoveTests(TestDatabase database)
{
    private readonly List<string> _log = [];

    private async Task<(Database A, Database B)> TwoEmptyDatabasesAsync()
    {
        database.SkipIfNotMySql();
        var baseBuilder = new MySqlConnectionStringBuilder(database.ConnectionString);
        Database Make(string suffix)
        {
            var b = new MySqlConnectionStringBuilder(baseBuilder.ConnectionString) { Database = baseBuilder.Database + suffix };
            return Database.MySql(b.ConnectionString);
        }
        var a = Make("_move_a");
        var b = Make("_move_b");
        foreach (var d in new[] { a, b })
        {
            await using var db = d.NewContext();
            await db.Database.EnsureDeletedAsync();
        }
        return (a, b);
    }

    [Fact]
    public async Task Copy_keeps_every_row_refuses_a_full_target_and_replace_works()
    {
        var (a, b) = await TwoEmptyDatabasesAsync();
        await using var _ = a;
        await using var __ = b;
        var mover = new DataMover(_log.Add);

        await new Seeder(_log.Add).SeedAsync(a, days: 3, randomSeed: 7);
        await mover.CopyAsync(a, b, replace: false);
        Assert.True(await mover.CheckAsync(a, b, null));

        // a second copy over a target that has data is refused, and nothing changes
        await Assert.ThrowsAsync<TargetNotEmptyException>(() => mover.CopyAsync(a, b, replace: false));

        // new work in the source, then --replace
        await new Seeder(_log.Add).SeedAsync(a, days: 1, randomSeed: 8);
        Assert.False(await mover.CheckAsync(a, b, null));
        await mover.CopyAsync(a, b, replace: true);
        Assert.True(await mover.CheckAsync(a, b, null));

        await using var source = a.NewContext();
        await using var target = b.NewContext();
        Assert.Equal(await source.Orders.CountAsync(), await target.Orders.CountAsync());
        Assert.Equal(await source.Users.CountAsync(), await target.Users.CountAsync());
        Assert.True(await target.Orders.CountAsync() > 300);
    }

    [Fact]
    public async Task One_cent_difference_is_found_and_the_report_shows_no_customer_data()
    {
        var (a, b) = await TwoEmptyDatabasesAsync();
        await using var _ = a;
        await using var __ = b;
        var mover = new DataMover(_log.Add);
        await new Seeder(_log.Add).SeedAsync(a, days: 2, randomSeed: 9);
        await mover.CopyAsync(a, b, replace: false);

        int changedId;
        string customerPhone;
        await using (var target = b.NewContext())
        {
            var order = await target.Orders.OrderBy(o => o.Id).Skip(5).FirstAsync();
            order.Amount += 0.01m;
            await target.SaveChangesAsync();
            changedId = order.Id;
            customerPhone = order.CustomerPhone;
        }

        var report = Path.GetTempFileName();
        Assert.False(await mover.CheckAsync(a, b, report));
        var text = await File.ReadAllTextAsync(report);
        Assert.Contains($"id {changedId} differs in Amount", text);
        Assert.Contains("NOT identical", text);
        Assert.DoesNotContain(customerPhone, text);
        Assert.DoesNotContain("زبون", text);
    }

    [Fact]
    public void Values_compare_the_same_on_both_engines()
    {
        Assert.Equal(DataMover.Format(12.50m), DataMover.Format(12.5m));
        Assert.Equal(DataMover.Format(new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc)),
                     DataMover.Format(new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Unspecified)));
        Assert.Equal("∅", DataMover.Format(null));
    }
}
