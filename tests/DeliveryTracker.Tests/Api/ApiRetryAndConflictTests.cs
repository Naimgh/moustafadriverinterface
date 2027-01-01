using System.Net.Http.Json;
using DeliveryTracker.Api;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using DeliveryTracker.Tests.Infrastructure;

namespace DeliveryTracker.Tests.Api;

[Collection(DatabaseCollection.Name)]
public class ApiRetryAndConflictTests(TestDatabase database) : ApiTest(database)
{
    private static HttpRequestMessage Post(string url, object body, string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: Json) };
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        return request;
    }

    [Fact]
    public async Task Retrying_a_create_with_the_same_key_does_not_create_a_second_order()
    {
        await StartAsync();
        var admin = await AdminAsync();
        var (areaId, driverId) = await SeedAsync(admin);
        var order = NewOrder(areaId, driverId);

        var first = await admin.SendAsync(Post("/api/v1/orders", order, "key-1"));
        var retry = await admin.SendAsync(Post("/api/v1/orders", order, "key-1"));

        Assert.Equal(201, (int)first.StatusCode);
        Assert.Equal(201, (int)retry.StatusCode);
        var id1 = (await first.Content.ReadFromJsonAsync<CreatedDto>(Json))!.Id;
        var id2 = (await retry.Content.ReadFromJsonAsync<CreatedDto>(Json))!.Id;
        Assert.Equal(id1, id2);
        Assert.Single(await GetAsync<List<OrderDto>>(admin, $"/api/v1/orders?date={Day1}"));

        // Same key with a different order is refused; no key means a normal new order
        await ProblemAsync(await admin.SendAsync(Post("/api/v1/orders", order with { Amount = 99m }, "key-1")), 422);
        await Ok(await admin.SendAsync(Post("/api/v1/orders", order, null)));
        Assert.Equal(2, (await GetAsync<List<OrderDto>>(admin, $"/api/v1/orders?date={Day1}")).Count);
    }

    [Fact]
    public async Task A_failed_create_is_not_remembered_so_the_fixed_request_can_use_the_same_key()
    {
        await StartAsync();
        var admin = await AdminAsync();
        var (areaId, driverId) = await SeedAsync(admin);

        await ProblemAsync(await admin.SendAsync(Post("/api/v1/orders", NewOrder(areaId, driverId, phone: "1"), "key-2")), 400);
        // A changed request with the same key would be 422 if the failure had been stored
        Assert.Equal(201, (int)(await admin.SendAsync(Post("/api/v1/orders", NewOrder(areaId, driverId), "key-2"))).StatusCode);
    }

    [Fact]
    public async Task Edits_based_on_an_old_version_get_409()
    {
        await StartAsync();
        var admin = await AdminAsync();
        var (areaId, driverId) = await SeedAsync(admin);
        await Ok(await admin.PostAsJsonAsync("/api/v1/orders", NewOrder(areaId, driverId), Json));
        var loaded = Assert.Single(await GetAsync<List<OrderDto>>(admin, $"/api/v1/orders?date={Day1}"));
        Assert.Equal(1, loaded.Version);

        await Ok(await admin.PatchAsJsonAsync($"/api/v1/orders/{loaded.Id}/status", new StatusInput(OrderStatus.Delivered, loaded.Version), Json));

        var stale = NewOrder(areaId, driverId, 50m) with { Version = loaded.Version };
        var problem = await ProblemAsync(await admin.PutAsJsonAsync($"/api/v1/orders/{loaded.Id}", stale, Json), 409);
        Assert.Equal(OrderService.ConflictMessage, problem.Detail);
        await ProblemAsync(await admin.PatchAsJsonAsync($"/api/v1/orders/{loaded.Id}/status", new StatusInput(OrderStatus.Returned, 1), Json), 409);

        var current = Assert.Single(await GetAsync<List<OrderDto>>(admin, $"/api/v1/orders?date={Day1}"));
        Assert.Equal(2, current.Version);
        Assert.Equal(10m, current.Amount);
    }

    [Fact]
    public async Task Audit_log_is_for_admins()
    {
        await StartAsync();
        var admin = await AdminAsync();
        var (areaId, driverId) = await SeedAsync(admin);
        var created = await (await admin.PostAsJsonAsync("/api/v1/orders", NewOrder(areaId, driverId), Json)).Content.ReadFromJsonAsync<CreatedDto>(Json);

        var log = await GetAsync<List<AuditDto>>(admin, $"/api/v1/audit?entity=Order&entityId={created!.Id}");
        var entry = Assert.Single(log);
        Assert.Equal(AuditActions.Created, entry.Action);
        Assert.Equal("admin", entry.UserName);

        var staff = await StaffAsync(admin);
        Assert.Equal(403, (int)(await staff.GetAsync("/api/v1/audit")).StatusCode);
    }
}
