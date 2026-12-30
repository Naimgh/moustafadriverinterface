using System.Security.Cryptography;
using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;

namespace DeliveryTracker.Api.Security;

/// <summary>
/// One-time key for creating the first admin (POST /auth/setup), so nobody who finds the address first can take over
/// an empty system.
/// * On AWS (<c>Setup:KeyParameter</c> set): a random key, created when needed and kept encrypted in SSM Parameter Store.
///   The owner reads it in the AWS console. It is deleted once the first admin exists.
/// * On your computer (Development/Testing, no parameter): no key is needed.
/// * Production without a parameter: first-admin setup through the API is switched off.
/// </summary>
public interface ISetupKeyStore
{
    /// <summary>null = setup switched off; "" = no key needed; otherwise the key.</summary>
    Task<string?> GetOrCreateAsync();

    Task ForgetAsync();
}

internal sealed class NoSetupKey : ISetupKeyStore
{
    public Task<string?> GetOrCreateAsync() => Task.FromResult<string?>(string.Empty);
    public Task ForgetAsync() => Task.CompletedTask;
}

internal sealed class SetupDisabled : ISetupKeyStore
{
    public Task<string?> GetOrCreateAsync() => Task.FromResult<string?>(null);
    public Task ForgetAsync() => Task.CompletedTask;
}

internal sealed class SsmSetupKey(IAmazonSimpleSystemsManagement ssm, string parameterName) : ISetupKeyStore
{
    public async Task<string?> GetOrCreateAsync()
    {
        try
        {
            return (await ssm.GetParameterAsync(new GetParameterRequest { Name = parameterName, WithDecryption = true })).Parameter.Value;
        }
        catch (ParameterNotFoundException)
        {
        }

        try
        {
            await ssm.PutParameterAsync(new PutParameterRequest
            {
                Name = parameterName,
                Type = ParameterType.SecureString,
                Value = RandomNumberGenerator.GetHexString(32, lowercase: true),
                Overwrite = false,
                Description = "Delivery Tracker: one-time key to create the first admin. Deleted after use.",
            });
        }
        catch (ParameterAlreadyExistsException)
        {
            // another instance created it at the same moment: read that one
        }
        return (await ssm.GetParameterAsync(new GetParameterRequest { Name = parameterName, WithDecryption = true })).Parameter.Value;
    }

    public async Task ForgetAsync()
    {
        try
        {
            await ssm.DeleteParameterAsync(new DeleteParameterRequest { Name = parameterName });
        }
        catch (ParameterNotFoundException)
        {
        }
    }
}

public static class SetupKeys
{
    public static void Add(WebApplicationBuilder builder)
    {
        var parameter = builder.Configuration["Setup:KeyParameter"];
        if (!string.IsNullOrWhiteSpace(parameter))
        {
            builder.Services.AddSingleton<IAmazonSimpleSystemsManagement>(_ => new AmazonSimpleSystemsManagementClient());
            builder.Services.AddSingleton<ISetupKeyStore>(sp =>
                new SsmSetupKey(sp.GetRequiredService<IAmazonSimpleSystemsManagement>(), parameter));
        }
        else if (builder.Environment.IsProduction())
        {
            builder.Services.AddSingleton<ISetupKeyStore, SetupDisabled>();
        }
        else
        {
            builder.Services.AddSingleton<ISetupKeyStore, NoSetupKey>();
        }
    }

    public static bool Matches(string expected, string? given) =>
        given is not null && CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(expected), System.Text.Encoding.UTF8.GetBytes(given.Trim()));
}
