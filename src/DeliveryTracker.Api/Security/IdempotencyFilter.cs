using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DeliveryTracker.Api.Security;

/// <summary>
/// Safe retries for "create" calls. If the client sends the header <c>Idempotency-Key</c>:
/// * first time: the call runs and a successful answer is stored for 24 hours;
/// * same key + same request again: the stored answer is returned and nothing runs twice;
/// * same key + different request: 422; same key while the first call is still running: 409.
/// Without the header the call runs normally.
/// </summary>
internal sealed class IdempotencyFilter(
    IDbContextFactory<AppDbContext> dbFactory, IOptions<JsonOptions> jsonOptions, TimeProvider? time = null) : IEndpointFilter
{
    public const string Header = "Idempotency-Key";
    private static readonly TimeSpan KeepFor = TimeSpan.FromHours(24);

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var key = http.Request.Headers[Header].ToString().Trim();
        if (key.Length == 0) return await next(context);
        if (key.Length > 100)
            return Results.Problem(detail: "Idempotency-Key طويل كتير (100 حرف بالكتير).", statusCode: StatusCodes.Status400BadRequest);

        var userName = http.User.Identity?.Name ?? string.Empty;
        var hash = Hash(http, context.Arguments);
        var now = (time ?? TimeProvider.System).GetUtcNow().UtcDateTime;

        await using var db = await dbFactory.CreateDbContextAsync();
        var cutoff = now - KeepFor;
        await db.IdempotencyRecords.Where(r => r.CreatedAt < cutoff).ExecuteDeleteAsync();

        var existing = await db.IdempotencyRecords.FindAsync(userName, key);
        if (existing is not null) return Replay(existing, hash);

        var record = new IdempotencyRecord { UserName = userName, Key = key, RequestHash = hash, CreatedAt = now };
        db.IdempotencyRecords.Add(record);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // The same key arrived twice at the same moment: the other call wins.
            return Results.Problem(detail: "نفس الطلب عم يتنفّذ هلّق. انطر شوي.", statusCode: StatusCodes.Status409Conflict);
        }

        object? result;
        try
        {
            result = await next(context);
        }
        catch
        {
            await ForgetAsync(db, record);
            throw;
        }

        var (status, body) = Capture(result);
        if (status is >= 200 and < 300)
        {
            record.StatusCode = status;
            record.ResponseBody = body;
            await db.SaveChangesAsync();
        }
        else
        {
            await ForgetAsync(db, record); // failures are not remembered: the client may fix and retry
        }
        return result;
    }

    private static IResult Replay(IdempotencyRecord existing, string hash)
    {
        if (existing.RequestHash != hash)
            return Results.Problem(detail: "نفس Idempotency-Key انبعت مع طلب مختلف.", statusCode: StatusCodes.Status422UnprocessableEntity);
        if (existing.StatusCode is not int status)
            return Results.Problem(detail: "نفس الطلب عم يتنفّذ هلّق. انطر شوي.", statusCode: StatusCodes.Status409Conflict);
        return existing.ResponseBody is null
            ? Results.StatusCode(status)
            : Results.Content(existing.ResponseBody, "application/json", Encoding.UTF8, status);
    }

    private (int Status, string? Body) Capture(object? result)
    {
        var status = result switch
        {
            IStatusCodeHttpResult { StatusCode: int code } => code,
            IResult => StatusCodes.Status200OK,
            _ => StatusCodes.Status200OK,
        };
        object? value = result switch
        {
            IValueHttpResult v => v.Value,
            IResult => null,
            _ => result,
        };
        return (status, value is null ? null : JsonSerializer.Serialize(value, value.GetType(), jsonOptions.Value.SerializerOptions));
    }

    private static async Task ForgetAsync(AppDbContext db, IdempotencyRecord record)
    {
        db.IdempotencyRecords.Remove(record);
        await db.SaveChangesAsync();
    }

    /// <summary>Method + path + the request body as the endpoint received it (services are ignored).</summary>
    private string Hash(HttpContext http, IList<object?> arguments)
    {
        var body = arguments
            .Where(a => a is not null && a.GetType().Namespace?.StartsWith("DeliveryTracker.Api", StringComparison.Ordinal) == true)
            .Select(a => JsonSerializer.Serialize(a, a!.GetType(), jsonOptions.Value.SerializerOptions));
        var text = $"{http.Request.Method} {http.Request.Path}\n{string.Join('\n', body)}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
