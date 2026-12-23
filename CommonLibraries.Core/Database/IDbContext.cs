using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CommonLibraries;

/// <summary>The part of a <c>DbContext</c> that services need, so they can depend on an interface.</summary>
public interface IDbContext : IAsyncDisposable
{
    /// <summary>Database related operations: connection, transactions, migrations.</summary>
    DatabaseFacade Database { get; }

    /// <summary>Saves the tracked changes.</summary>
    int SaveChanges();

    /// <summary>Saves the tracked changes.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
