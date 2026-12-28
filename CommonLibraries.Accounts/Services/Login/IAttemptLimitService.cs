using CommonLibraries.Accounts.Models.Login;

namespace CommonLibraries.Accounts.Services.Login;

/// <summary>
/// Counts attempts in the database, so a limit holds for all servers together. An attempt adds its row first and counts the others
/// then: of many at the same moment, never more go on than the limit allows. It uses contexts of its own, because an attempt counts
/// also when the request fails.
/// </summary>
internal interface IAttemptLimitService
{
    /// <summary>
    /// Call it before the password is checked. The attempt counts as failed until <see cref="SucceedAsync"/>, so nobody gets around
    /// the limit by leaving before the answer.
    /// </summary>
    /// <param name="kind">Whether the name is one of the application or of the directory.</param>
    /// <param name="nameKey">The comparison form of the name, whether an account has it or not.</param>
    /// <param name="client">The client, from <see cref="ClientAddress"/>.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <returns>Null when the client has to wait. This attempt does not count then.</returns>
    Task<AccountAttempt?> BeginLoginAsync(AccountAttemptKind kind, string nameKey, string? client, CancellationToken cancelToken);

    /// <summary>The password was right. Earlier typing errors of this client for this name are forgotten.</summary>
    Task SucceedAsync(AccountAttempt attempt, CancellationToken cancelToken);

    /// <summary>The attempt does not count, because nobody has checked the password.</summary>
    Task TakeBackAsync(AccountAttempt attempt, CancellationToken cancelToken);

    /// <summary>Lets this client try this name again at once.</summary>
    Task ForgetAsync(AccountAttemptKind kind, string nameKey, string? client, CancellationToken cancelToken);

    /// <summary>True for one failed attempt only: the one after which somebody has to wait for this name.</summary>
    Task<bool> ReachedLimitAsync(AccountAttempt attempt, CancellationToken cancelToken);

    /// <summary>Counts a registration, or a request for an email. False when the client has to wait.</summary>
    Task<bool> TryRequestAsync(AccountAttemptKind kind, string? client, CancellationToken cancelToken);
}
