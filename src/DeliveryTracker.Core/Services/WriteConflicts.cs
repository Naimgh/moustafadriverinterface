using Npgsql;

namespace DeliveryTracker.Core.Services;

/// <summary>
/// Aurora DSQL does not lock rows: when two saves touch the same rows at the same moment, one of them fails with
/// SQLSTATE 40001 and must simply be tried again (P3 spike). This runs the whole operation again, from a fresh
/// database context, up to <see cref="MaxAttempts"/> times. On MySQL it never triggers.
/// </summary>
public static class WriteConflicts
{
    public const int MaxAttempts = 3;

    public static async Task<T> RetryAsync<T>(Func<Task<T>> operation, Func<TimeSpan, Task>? delay = null)
    {
        var wait = delay ?? (pause => Task.Delay(pause));
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (Exception ex) when (attempt < MaxAttempts && IsConflict(ex))
            {
                await wait(TimeSpan.FromMilliseconds(50 * attempt + Random.Shared.Next(50)));
            }
        }
    }

    /// <summary>True for a DSQL optimistic-concurrency conflict (SQLSTATE 40001), also when wrapped by EF Core.</summary>
    public static bool IsConflict(Exception? exception)
    {
        for (var ex = exception; ex is not null; ex = ex.InnerException)
            if (ex is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure }) return true;
        return false;
    }
}
