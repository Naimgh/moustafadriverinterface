using System.Net.Http.Json;
using DeliveryTracker.Api;
using DeliveryTracker.Api.Security;
using DeliveryTracker.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace DeliveryTracker.Tests.Api;

/// <summary>On AWS the first admin needs the one-time key from SSM Parameter Store.</summary>
[Collection(DatabaseCollection.Name)]
public class ApiSetupKeyTests(TestDatabase database) : ApiTest(database)
{
    private sealed class FixedKey(string? key) : ISetupKeyStore
    {
        public bool Forgotten { get; private set; }
        public Task<string?> GetOrCreateAsync() => Task.FromResult(Forgotten ? "new-key" : key);
        public Task ForgetAsync() { Forgotten = true; return Task.CompletedTask; }
    }

    private async Task<HttpClient> ClientWithAsync(ISetupKeyStore store)
    {
        var factory = Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(store)));
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false,
        });
        await RefreshXsrfAsync(client);
        return client;
    }

    [Fact]
    public async Task First_admin_needs_the_right_key_and_the_key_is_then_deleted()
    {
        await StartAsync();
        var store = new FixedKey("k3y-from-ssm");
        var client = await ClientWithAsync(store);

        var status = await GetAsync<SetupStatusDto>(client, "/api/v1/auth/setup-status");
        Assert.True(status.NeedsSetup);
        Assert.True(status.NeedsSetupKey);

        await ProblemAsync(await client.PostAsJsonAsync("/api/v1/auth/setup", new SetupInput("A", "admin", "secret1"), Json), 403);
        await ProblemAsync(await client.PostAsJsonAsync("/api/v1/auth/setup", new SetupInput("A", "admin", "secret1", "wrong"), Json), 403);
        Assert.True((await GetAsync<SetupStatusDto>(client, "/api/v1/auth/setup-status")).NeedsSetup); // nobody was created

        await Ok(await client.PostAsJsonAsync("/api/v1/auth/setup", new SetupInput("A", "admin", "secret1", " k3y-from-ssm "), Json));
        Assert.True(store.Forgotten);
        Assert.False((await GetAsync<SetupStatusDto>(client, "/api/v1/auth/setup-status")).NeedsSetup);
    }

    [Fact]
    public async Task Setup_can_be_switched_off()
    {
        await StartAsync();
        var client = await ClientWithAsync(new FixedKey(null));

        Assert.True((await GetAsync<SetupStatusDto>(client, "/api/v1/auth/setup-status")).SetupDisabled);
        await ProblemAsync(await client.PostAsJsonAsync("/api/v1/auth/setup", new SetupInput("A", "admin", "secret1", "x"), Json), 403);
    }
}
