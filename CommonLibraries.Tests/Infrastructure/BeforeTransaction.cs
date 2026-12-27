using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>
/// Does something else once, right before a transaction begins. So a test can let another request win a race, on every engine: with
/// SQLite, nobody else could write inside the transaction.
/// </summary>
internal sealed class BeforeTransaction : DbTransactionInterceptor
{
    /// <summary>What to do; null again once it runs.</summary>
    public Func<Task>? Action { get; set; }

    public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(DbConnection connection, TransactionStartingEventData eventData,
        InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
    {
        if (Action is { } once)
        {
            Action = null;
            await once();
        }
        return result;
    }
}
