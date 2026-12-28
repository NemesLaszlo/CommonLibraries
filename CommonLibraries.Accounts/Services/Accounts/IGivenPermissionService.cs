using CommonLibraries.Accounts.Services.Login.Directory;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>
/// Brings what the settings and the directory give to an account up to date. What an administrator gave stays as it is.
/// </summary>
internal interface IGivenPermissionService
{
    /// <summary>Changes only what differs. The last administrator stays one, and the log warns.</summary>
    /// <param name="accountId">An account of the directory. When it has just been deleted, nothing happens.</param>
    /// <param name="given">All that the settings and the directory give now.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    Task UpdateAsync(Guid accountId, IReadOnlyCollection<DirectoryPermission> given, CancellationToken cancelToken);
}
