using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CommonLibraries;

/// <summary>Begins transactions that work the same way on every engine.</summary>
public static class TransactionExtensions
{
    /// <summary>
    /// Begins a transaction in which each statement sees what others have committed by then. MySQL would otherwise go on with the rows as they
    /// were at the first read, also after it waited for the lock of somebody else.
    /// </summary>
    public static Task<IDbContextTransaction> BeginAsync(this IDbContext db, CancellationToken cancelToken = default) =>
        db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancelToken);
}
