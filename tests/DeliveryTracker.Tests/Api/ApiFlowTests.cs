using System.Net.Http.Headers;
using System.Net.Http.Json;
using DeliveryTracker.Api;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using DeliveryTracker.Tests.Import;
using DeliveryTracker.Tests.Infrastructure;

namespace DeliveryTracker.Tests.Api;

[Collection(DatabaseCollection.Name)]
public class ApiFlowTests(TestDatabase database) : ApiTest(database)
{
    [Fact]
    public async Task A_full_day_orders_status_settlement_lock_export_and_reopen()
    {
        await StartAsync();
        var admin = await AdminAsync();
        var (areaId, driverId) = await SeedAsync(admin);

        await Ok(await admin.PostAsJsonAsync("/api/v1/orders", NewOrder(areaId, driverId, 10m), Json));
        await Ok(await admin.PostAsJsonAsync("/api/v1/orders", NewOrder(areaId, driverId, 5m, phone: "71111112"), Json));
        var orders = await GetAsync<List<OrderDto>>(admin, $"/api/v1/orders?date={Day1}");
        Assert.Equal(2, orders.Count);
        Assert.All(orders, o => Assert.Equal("Hamra", o.AreaName));
        Assert.All(orders, o => Assert.Equal(1.5m, o.Commission));

        var delivered = orders.Single(o => o.Amount == 10m);
        var returned = orders.Single(o => o.Amount == 5m);
        await Ok(await admin.PatchAsJsonAsync($"/api/v1/orders/{delivered.Id}/status", new StatusInput(OrderStatus.Delivered), Json));
        await Ok(await admin.PatchAsJsonAsync($"/api/v1/orders/{returned.Id}/status", new StatusInput(OrderStatus.Returned), Json));

        var only = await GetAsync<List<OrderDto>>(admin, $"/api/v1/orders?date={Day1}&status=Delivered");
        Assert.Equal(delivered.Id, Assert.Single(only).Id);

        var dashboard = await GetAsync<DashboardDto>(admin, $"/api/v1/dashboard?date={Day1}");
        Assert.Equal(8.5m, dashboard.Summary.Net);

        var row = Assert.Single(await GetAsync<List<SettlementRowDto>>(admin, $"/api/v1/settlements?date={Day1}"));
        Assert.Equal(8.5m, row.Due);
        Assert.False(row.IsSettled);

        await Ok(await admin.PostAsJsonAsync("/api/v1/settlements", new SettleInput(driverId, DateOnly.Parse(Day1), 8m, "short"), Json));
        row = Assert.Single(await GetAsync<List<SettlementRowDto>>(admin, $"/api/v1/settlements?date={Day1}"));
        Assert.True(row.IsSettled);
        Assert.True(row.CanReopen);
        Assert.Equal(0.5m, row.Settled!.Balance);
        Assert.Equal("admin", row.Settled.SettledBy);

        // Closing twice, or changing a locked order, is a conflict
        await ProblemAsync(await admin.PostAsJsonAsync("/api/v1/settlements", new SettleInput(driverId, DateOnly.Parse(Day1), 8m, null), Json), 409);
        var locked = await ProblemAsync(await admin.PatchAsJsonAsync($"/api/v1/orders/{delivered.Id}/status", new StatusInput(OrderStatus.Returned), Json), 409);
        Assert.Equal(OrderService.LockedMessage, locked.Detail);
        await ProblemAsync(await admin.DeleteAsync($"/api/v1/orders/{delivered.Id}"), 409);

        // Excel
        var export = await admin.GetAsync($"/api/v1/settlements/export?date={Day1}");
        await Ok(export);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", export.Content.Headers.ContentType?.MediaType);
        Assert.True((await export.Content.ReadAsByteArrayAsync()).Length > 1000);

        // Reopen unlocks
        await Ok(await admin.DeleteAsync($"/api/v1/settlements/{driverId}/{Day1}"));
        await Ok(await admin.PatchAsJsonAsync($"/api/v1/orders/{delivered.Id}/status", new StatusInput(OrderStatus.Assigned), Json));
    }

    [Fact]
    public async Task Editing_an_order_keeps_its_status_from_the_request()
    {
        await StartAsync();
        var admin = await AdminAsync();
        var (areaId, driverId) = await SeedAsync(admin);
        await Ok(await admin.PostAsJsonAsync("/api/v1/orders", NewOrder(areaId, driverId), Json));
        var order = Assert.Single(await GetAsync<List<OrderDto>>(admin, $"/api/v1/orders?date={Day1}"));

        var edit = NewOrder(areaId, driverId, 12.25m, customer: "Ali Edited") with { Status = OrderStatus.Delivered };
        await Ok(await admin.PutAsJsonAsync($"/api/v1/orders/{order.Id}", edit, Json));

        var saved = Assert.Single(await GetAsync<List<OrderDto>>(admin, $"/api/v1/orders?date={Day1}"));
        Assert.Equal(12.25m, saved.Amount);
        Assert.Equal("Ali Edited", saved.CustomerName);
        Assert.Equal(OrderStatus.Delivered, saved.Status);
        Assert.NotNull(saved.DeliveredAt);
    }

    [Fact]
    public async Task Rule_errors_come_back_as_400_with_the_arabic_message()
    {
        await StartAsync();
        var admin = await AdminAsync();
        var (areaId, driverId) = await SeedAsync(admin);

        var problem = await ProblemAsync(await admin.PostAsJsonAsync("/api/v1/orders", NewOrder(areaId, driverId, phone: "123"), Json), 400);
        Assert.Contains("6", problem.Detail);

        await ProblemAsync(await admin.PostAsJsonAsync("/api/v1/areas", new NameInput("Hamra"), Json), 400); // duplicate
        await ProblemAsync(await admin.PutAsJsonAsync("/api/v1/settings", new SettingsDto("Co", "USD", "$", 1m, "Not/AZone"), Json), 400);
        await ProblemAsync(await admin.GetAsync("/api/v1/orders/search"), 400); // nothing to search for
    }

    [Fact]
    public async Task Search_and_settings()
    {
        await StartAsync();
        var admin = await AdminAsync();
        var (areaId, driverId) = await SeedAsync(admin);
        await Ok(await admin.PostAsJsonAsync("/api/v1/orders", NewOrder(areaId, driverId, phone: "71234567", reference: "100231"), Json));
        await Ok(await admin.PostAsJsonAsync("/api/v1/orders", NewOrder(areaId, driverId, phone: "76999888", date: "2026-01-11", customer: "Sara"), Json));

        var byPhone = await GetAsync<SearchResultDto>(admin, "/api/v1/orders/search?text=2345");
        Assert.Equal("100231", Assert.Single(byPhone.Items).Reference);

        var all = await GetAsync<SearchResultDto>(admin, $"/api/v1/orders/search?driverId={driverId}&limit=1");
        Assert.Equal(2, all.TotalCount);
        Assert.Single(all.Items);
        Assert.Equal(new DateOnly(2026, 1, 11), all.Items[0].OrderDate);

        await Ok(await admin.PutAsJsonAsync("/api/v1/settings", new SettingsDto("Test Co", "lbp", "L.L", 2m, "Asia/Beirut"), Json));
        var settings = await GetAsync<SettingsDto>(admin, "/api/v1/settings");
        Assert.Equal("LBP", settings.CurrencyCode);
        Assert.Equal(2m, settings.DefaultDeliveryFee);
    }

    [Fact]
    public async Task Pdf_import_parse_then_commit_and_duplicates_are_reported()
    {
        await StartAsync();
        var admin = await AdminAsync();
        var (areaId, driverId) = await SeedAsync(admin, driverName: "Test Driver");
        var pdf = SyntheticTaskListPdf.Build("10/01/2026",
        [
            new("100231", "Shop", "Ali Test", "70123451", "Hamra Beirut", "10.00", "Test Driver"),
            new("100232", "Shop", "Sara Demo", "70123452", "Verdun", "15.50", "Test Driver"),
        ], footerTotal: "25.50");

        var parsed = await ParseAsync(admin, pdf);
        var file = Assert.Single(parsed.Files);
        Assert.Equal(new DateOnly(2026, 1, 10), file.Date);
        Assert.Equal(2, file.Rows.Count);
        Assert.Empty(file.Warnings);
        Assert.Equal(driverId, parsed.DriverMatches["test driver"]);
        Assert.Null(parsed.AreaMatches["verdun"]); // unknown: the user must choose
        Assert.Empty(parsed.ExistingReferences);

        var outcomes = await (await admin.PostAsJsonAsync("/api/v1/imports/commit", new ImportCommitInput(
        [
            new(file.Rows[0], file.Date!.Value, areaId, null, driverId),
            new(file.Rows[1], file.Date!.Value, null, "Verdun", driverId), // new area, created by the admin
        ], Remember: true), Json)).Content.ReadFromJsonAsync<List<ImportOutcomeDto>>(Json);
        Assert.All(outcomes!, o => Assert.Null(o.Error));

        Assert.Equal(2, (await GetAsync<List<OrderDto>>(admin, $"/api/v1/orders?date={Day1}")).Count);
        Assert.Equal(2, (await GetAsync<List<AreaDto>>(admin, "/api/v1/areas")).Count);

        var again = await ParseAsync(admin, pdf);
        Assert.Equal(new[] { "100231", "100232" }, again.ExistingReferences);
        Assert.NotNull(again.AreaMatches["verdun"]); // remembered
    }

    [Fact]
    public async Task Staff_import_cannot_create_new_areas()
    {
        await StartAsync();
        var admin = await AdminAsync();
        var (_, driverId) = await SeedAsync(admin);
        var staff = await StaffAsync(admin);
        var row = new DeliveryTracker.Core.Services.Import.TaskListRow(1, "100299", "Shop", "Ali", "70123451", "Nowhere", 3m, "Test Driver");

        var outcomes = await (await staff.PostAsJsonAsync("/api/v1/imports/commit",
                new ImportCommitInput([new(row, DateOnly.Parse(Day1), null, "Nowhere", driverId)], false), Json))
            .Content.ReadFromJsonAsync<List<ImportOutcomeDto>>(Json);

        Assert.Equal(AppRoles.AdminOnlyMessage, Assert.Single(outcomes!).Error);
        Assert.Empty(await GetAsync<List<OrderDto>>(staff, $"/api/v1/orders?date={Day1}"));
    }

    private static async Task<ParseResultDto> ParseAsync(HttpClient client, byte[] pdf)
    {
        using var content = new MultipartFormDataContent();
        var part = new ByteArrayContent(pdf);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(part, "files", "list.pdf");
        var response = await client.PostAsync("/api/v1/imports/parse", content);
        await Ok(response);
        return (await response.Content.ReadFromJsonAsync<ParseResultDto>(Json))!;
    }
}
