using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace DeliveryTracker.Core.Data;

/// <summary>
/// Aurora DSQL supports only REPEATABLE READ transactions, but Npgsql starts transactions as READ COMMITTED
/// by default. This starts every EF transaction (SaveChanges and BeginTransaction) as REPEATABLE READ instead.
/// Add it only for PostgreSQL / DSQL: <c>options.UseNpgsql(...).AddInterceptors(new DsqlTransactionInterceptor())</c>.
/// </summary>
public sealed class DsqlTransactionInterceptor : DbTransactionInterceptor
{
    public override InterceptionResult<DbTransaction> TransactionStarting(
        DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result) =>
        NeedsChange(eventData.IsolationLevel)
            ? InterceptionResult<DbTransaction>.SuppressWithResult(connection.BeginTransaction(IsolationLevel.RepeatableRead))
            : result;

    public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
        DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result,
        CancellationToken cancellationToken = default) =>
        NeedsChange(eventData.IsolationLevel)
            ? InterceptionResult<DbTransaction>.SuppressWithResult(
                await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken))
            : result;

    private static bool NeedsChange(IsolationLevel level) =>
        level is IsolationLevel.Unspecified or IsolationLevel.ReadCommitted or IsolationLevel.ReadUncommitted;
}
