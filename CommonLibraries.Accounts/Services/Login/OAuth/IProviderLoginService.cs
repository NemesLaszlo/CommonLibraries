using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>The way to Microsoft, Google or Okta, and back.</summary>
internal interface IProviderLoginService
{
    /// <summary>Begins a login.</summary>
    /// <param name="context">The request. Its response gets the cookies that the way back needs.</param>
    /// <param name="name">The name of the provider.</param>
    /// <param name="returnUrl">The path in this application to go to afterwards. An address of another site is ignored.</param>
    /// <param name="linkingSession">The id of the session whose account gets the login, or null to sign in.</param>
    /// <returns>The address to send the browser to: that of the provider, or the page that says why it does not work.</returns>
    Task<string> StartAsync(HttpContext context, string name, string? returnUrl, Guid? linkingSession = null);

    /// <summary>Answers a browser that comes back from the provider, by sending it to a page of the application.</summary>
    Task CompleteAsync(HttpContext context, string name);
}
