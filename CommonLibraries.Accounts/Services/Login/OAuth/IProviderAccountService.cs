using CommonLibraries.Accounts.Models.Login;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>
/// What the application does with somebody whom a provider has identified. An exception is logged, and the person reads
/// <see cref="ProviderLoginError.Failed"/>.
/// </summary>
internal interface IProviderAccountService
{
    /// <summary>Signs in with the account of this person, or with a new one.</summary>
    /// <returns>Why not, or null when the person is signed in.</returns>
    Task<ProviderLoginError?> SignInAsync(HttpContext context, ProviderUser user);

    /// <summary>Links the login to the account of a session. The browser can have another session by now, or none.</summary>
    /// <param name="context">The request.</param>
    /// <param name="user">Who signed in at the provider.</param>
    /// <param name="session">The id of the session that began this.</param>
    /// <returns>Why not, or null when the login is linked.</returns>
    Task<ProviderLoginError?> LinkAsync(HttpContext context, ProviderUser user, Guid session);
}
