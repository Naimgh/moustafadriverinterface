using DeliveryTracker.Core.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DeliveryTracker.Tests.Unit;

public class WriteConflictsTests
{
    private static PostgresException Conflict() =>
        new("change conflicts with another transaction, please retry", "ERROR", "ERROR", PostgresErrorCodes.SerializationFailure);

    private static Task NoWait(TimeSpan _) => Task.CompletedTask;

    [Fact]
    public async Task A_conflict_is_tried_again_and_the_second_try_wins()
    {
        var calls = 0;
        var result = await WriteConflicts.RetryAsync(() =>
        {
            calls++;
            if (calls == 1) throw new DbUpdateException("save failed", Conflict()); // as EF Core wraps it
            return Task.FromResult<string?>(null);
        }, NoWait);

        Assert.Null(result);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task It_gives_up_after_three_tries()
    {
        var calls = 0;
        await Assert.ThrowsAsync<PostgresException>(() => WriteConflicts.RetryAsync<string?>(() =>
        {
            calls++;
            throw Conflict();
        }, NoWait));
        Assert.Equal(WriteConflicts.MaxAttempts, calls);
    }

    [Fact]
    public async Task Other_errors_are_not_retried()
    {
        var calls = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => WriteConflicts.RetryAsync<string?>(() =>
        {
            calls++;
            throw new InvalidOperationException("bug");
        }, NoWait));
        Assert.Equal(1, calls);
        Assert.False(WriteConflicts.IsConflict(new PostgresException("dup", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation)));
    }
}
