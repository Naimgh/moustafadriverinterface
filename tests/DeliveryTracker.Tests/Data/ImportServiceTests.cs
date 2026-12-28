using DeliveryTracker.Tests.Infrastructure;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services.Import;

namespace DeliveryTracker.Tests.Data;

[Collection(DatabaseCollection.Name)]
public class ImportServiceTests(TestDatabase database) : DatabaseTest(database)
{
    [Fact]
    public async Task Driver_matches_exactly_or_by_a_unique_first_name()
    {
        await StartAsync();
        var mostafa = await AddDriverAsync("Mostafa", "70000001");
        await AddDriverAsync("Hassan Ali", "70000002");
        await AddDriverAsync("Hassan Omar", "70000003");

        var result = await Import.MatchDriversAsync(["MOSTAFA", "mostafa jnub", "hassan", "nobody"]);

        Assert.Equal(mostafa.Id, result["mostafa"]);
        Assert.Equal(mostafa.Id, result["mostafa jnub"]);
        Assert.Null(result["hassan"]);  // two drivers start with "hassan": never guess
        Assert.Null(result["nobody"]);
    }

    [Fact]
    public async Task Inactive_drivers_are_not_matched()
    {
        await StartAsync();
        await AddDriverAsync("Mostafa", "70000001", active: false);
        Assert.Null((await Import.MatchDriversAsync(["Mostafa"]))["mostafa"]);
    }

    [Fact]
    public async Task Remembered_text_wins_over_name_matching()
    {
        await StartAsync();
        var hamra = await AddAreaAsync("Hamra");
        var verdun = await AddAreaAsync("Verdun");

        await Import.RememberAsync(ImportAlias.AreaKind, "  Hamra  Street 5 ", verdun.Id);
        await Import.RememberAsync(ImportAlias.AreaKind, "Hamra Street 5", hamra.Id); // updates the same alias

        var result = await Import.MatchAreasAsync(["hamra street 5", "Verdun", "unknown place"]);

        Assert.Equal(hamra.Id, result["hamra street 5"]);
        Assert.Equal(verdun.Id, result["verdun"]);
        Assert.Null(result["unknown place"]);
    }

    [Fact]
    public async Task Existing_references_are_reported_as_duplicates()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        var area = await AddAreaAsync();
        await AddOrderAsync(driver, area, Day1, 1m, reference: "100231");

        var existing = await Import.GetExistingReferencesAsync(["100231", "100232", "", "100231"]);

        Assert.Equal(new[] { "100231" }, existing);
    }

    [Fact]
    public async Task Import_saves_each_order_with_the_normal_rules_and_reports_failures()
    {
        await StartAsync();
        var driver = await AddDriverAsync();
        var area = await AddAreaAsync();
        var ok = new TaskListRow(1, "100231", "Shop", "Ali", "70123451", "Hamra", 10m, "Driver One");
        var bad = new TaskListRow(2, "100232", "Shop", "Sara", "123", "Hamra", 5m, "Driver One");

        var outcomes = await Import.ImportAsync(
        [
            (ok, new Order { OrderDate = Day1, DriverId = driver.Id, AreaId = area.Id, CustomerPhone = ok.Phone, Amount = ok.Amount, Reference = ok.IssueNum }),
            (bad, new Order { OrderDate = Day1, DriverId = driver.Id, AreaId = area.Id, CustomerPhone = bad.Phone, Amount = bad.Amount, Reference = bad.IssueNum }),
        ]);

        Assert.Null(outcomes[0].Error);
        Assert.NotNull(outcomes[1].Error); // phone too short
        Assert.Single(await Orders.GetForDayAsync(Day1));
    }
}
