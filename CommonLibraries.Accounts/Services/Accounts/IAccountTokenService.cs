using System.Linq.Expressions;
using CommonLibraries.Accounts.Models.Accounts;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Makes and uses the tokens of links that work once. The database has only their hashes.</summary>
internal interface IAccountTokenService
{
    /// <summary>Makes a token.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="purpose">What the token is for.</param>
    /// <param name="emailKey">The address it is sent to, in the comparison form; null for a link that an administrator hands over.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    Task<string> CreateAsync(Guid accountId, AccountTokenPurpose purpose, string? emailKey, CancellationToken cancelToken);

    /// <summary>
    /// A token that works. Lock its account with <see cref="AccountLock"/> before <see cref="UseAsync"/>: a change of the account
    /// locks it first and then ends its tokens, and the other way round the two would block each other.
    /// </summary>
    /// <exception cref="AppException"><see cref="AccountError.InvalidToken"/>: the token does not work, or not any more.</exception>
    Task<AccountToken> FindAsync(string token, AccountTokenPurpose purpose, CancellationToken cancelToken);

    /// <summary>Uses a token up, in the transaction of what it allows. Of two requests at once only one gets it.</summary>
    /// <exception cref="AppException"><see cref="AccountError.InvalidToken"/>: the token does not work, or not any more.</exception>
    Task<AccountToken> UseAsync(string token, AccountTokenPurpose purpose, CancellationToken cancelToken);

    /// <summary>
    /// Ends the links to a new password that administrators have handed over. Goes where an account gets a permission: whoever made a link
    /// could have kept it, and would get the permission with it.
    /// </summary>
    Task EndHandedOverAsync(Guid accountId, CancellationToken cancelToken);

    /// <summary>Ends tokens that nobody has used.</summary>
    Task EndAsync(Expression<Func<AccountToken, bool>> which, CancellationToken cancelToken);
}
