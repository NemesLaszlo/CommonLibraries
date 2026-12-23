namespace CommonLibraries.Core.Database.MigrationLock;

/// <summary>
/// A cross-process lock that serializes the schema migration of one database between application nodes. The lock is
/// bound to its own database session: closing the session (or a crashed node) always frees it.
/// </summary>
internal interface IMigrationLock : IAsyncDisposable
{
    /// <summary>What is locked and where, for log messages.</summary>
    string Description { get; }

    /// <summary>Opens the session that holds the lock. Throws when the lock cannot be used (connection, permissions).</summary>
    Task OpenAsync(CancellationToken cancelToken);

    /// <summary>One non-blocking attempt: true when the lock is now held by this session, false when another session holds it.</summary>
    Task<bool> TryAcquireAsync(CancellationToken cancelToken);

    /// <summary>Releases a lock taken by <see cref="TryAcquireAsync"/>.</summary>
    Task ReleaseAsync(CancellationToken cancelToken);
}
