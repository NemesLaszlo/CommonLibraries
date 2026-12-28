using CommonLibraries.Accounts.Authorization;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>
/// What administrators do with accounts. An account that holds more than <see cref="AppPermissions.Public"/> can be changed only by somebody
/// with <see cref="AppPermissions.SuperAdmin"/>. Each method checks again what the actor holds at the moment of the change, because it can
/// have been taken away since the request began.
/// </summary>
/// <remarks>
/// They all throw an <see cref="AppException"/>: <see cref="AccountError.NotFound"/>, <see cref="AccountError.NotAllowed"/>, or
/// <see cref="AccountError.LastAdministrator"/>.
/// </remarks>
internal interface IAccountAdministrationService
{
    /// <summary>
    /// Replaces the permissions that administrators gave. What another one of the list includes is not stored. Those from the settings
    /// or the directory stay. Only for <see cref="AppPermissions.SuperAdmin"/>.
    /// </summary>
    /// <exception cref="AppException"><see cref="AccountError.InvalidInput"/>: the application does not have one of them.</exception>
    Task SetPermissionsAsync(Guid actorId, Guid accountId, IEnumerable<string> names, CancellationToken cancelToken);

    /// <summary>Disables an account, which ends its sessions and all links that were sent to it, or enables it again.</summary>
    Task SetDisabledAsync(Guid actorId, Guid accountId, bool disabled, CancellationToken cancelToken);

    /// <summary>
    /// Makes the token of a link to a new password, for the administrator to hand over. It goes to no address, so it proves none.
    /// </summary>
    Task<string> CreateResetTokenAsync(Guid actorId, Guid accountId, CancellationToken cancelToken);

    /// <summary>Deletes the account of somebody else, as <see cref="IAccountDeletionService"/> does it.</summary>
    /// <exception cref="AppException"><see cref="AccountError.DeletionBusy"/>: others write at the same moment.</exception>
    Task DeleteAsync(Guid actorId, Guid accountId, CancellationToken cancelToken);
}
