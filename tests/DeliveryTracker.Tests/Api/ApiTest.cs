using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DeliveryTracker.Api;
using DeliveryTracker.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DeliveryTracker.Tests.Api;

/// <summary>Starts the real API in memory against the test database.</summary>
public sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("RateLimiting:LoginPerMinute", "1000");
    }
}

/// <summary>
/// Base for API tests. Every concrete class must carry [Collection(DatabaseCollection.Name)].
/// Each test starts with <see cref="StartAsync"/> (empty database, no users).
/// </summary>
public abstract class ApiTest(TestDatabase database) : IAsyncDisposable
{
    public const string XsrfHeader = "X-XSRF-TOKEN";

    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    protected const string Day1 = "2026-01-10";

    private ApiFactory? _factory;

    protected ApiFactory Factory => _factory ?? throw new InvalidOperationException("Call StartAsync first.");

    protected async Task StartAsync()
    {
        database.SkipIfNotMySql();
        await database.ResetAsync(); // skips the test if no database is configured
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", database.ConnectionString);
        Environment.SetEnvironmentVariable("RateLimiting__LoginPerMinute", "1000");
        _factory = new ApiFactory(database.ConnectionString!);
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>A browser-like client: keeps cookies and sends the anti-forgery header.</summary>
    protected async Task<HttpClient> NewClientAsync()
    {
        var client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = false,
        });
        await RefreshXsrfAsync(client);
        return client;
    }

    protected static async Task RefreshXsrfAsync(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryDto>("/api/v1/antiforgery", Json);
        client.DefaultRequestHeaders.Remove(XsrfHeader);
        client.DefaultRequestHeaders.Add(XsrfHeader, token!.Token);
    }

    /// <summary>Creates the first admin through /auth/setup and returns a signed-in client.</summary>
    protected async Task<HttpClient> AdminAsync()
    {
        var client = await NewClientAsync();
        await Ok(await client.PostAsJsonAsync("/api/v1/auth/setup", new SetupInput("Admin User", "admin", "secret1"), Json));
        await RefreshXsrfAsync(client);
        return client;
    }

    protected async Task<HttpClient> LoginAsync(string userName, string password)
    {
        var client = await NewClientAsync();
        await Ok(await client.PostAsJsonAsync("/api/v1/auth/login", new LoginInput(userName, password, false), Json));
        await RefreshXsrfAsync(client);
        return client;
    }

    /// <summary>The admin creates a staff user, who then signs in on a new client.</summary>
    protected async Task<HttpClient> StaffAsync(HttpClient admin)
    {
        await Ok(await admin.PostAsJsonAsync("/api/v1/users", new CreateUserInput("Staff User", "staff", "secret2", "Staff"), Json));
        return await LoginAsync("staff", "secret2");
    }

    /// <summary>Admin adds one area and one driver; returns their ids.</summary>
    protected static async Task<(int AreaId, int DriverId)> SeedAsync(HttpClient admin, string driverName = "Test Driver")
    {
        await Ok(await admin.PostAsJsonAsync("/api/v1/areas", new NameInput("Hamra"), Json));
        await Ok(await admin.PostAsJsonAsync("/api/v1/drivers", new DriverInput(driverName, "70000001", null, null), Json));
        var area = (await admin.GetFromJsonAsync<List<AreaDto>>("/api/v1/areas", Json))!.Single();
        var driver = (await admin.GetFromJsonAsync<List<DriverDto>>("/api/v1/drivers", Json))!.Single();
        return (area.Id, driver.Id);
    }

    protected static OrderInput NewOrder(int areaId, int driverId, decimal amount = 10m, string phone = "71111111",
        string date = Day1, string? customer = "Ali Test", string? reference = null) =>
        new(DateOnly.Parse(date), reference, customer, phone, areaId, "Street 1", amount, driverId, null);

    /// <summary>Fails with the response body when the call was not a success.</summary>
    protected static async Task Ok(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            Assert.Fail($"{(int)response.StatusCode} {response.RequestMessage?.Method} {response.RequestMessage?.RequestUri}: {await response.Content.ReadAsStringAsync()}");
    }

    protected static async Task<ProblemDetails> ProblemAsync(HttpResponseMessage response, int expectedStatus)
    {
        Assert.Equal(expectedStatus, (int)response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Json);
        Assert.NotNull(problem);
        return problem;
    }

    protected static async Task<T> GetAsync<T>(HttpClient client, string url) =>
        (await client.GetFromJsonAsync<T>(url, Json))!;
}
