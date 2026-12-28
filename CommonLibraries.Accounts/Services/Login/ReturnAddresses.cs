using System.Text.Json;
using CommonLibraries.Accounts.Models.Login;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.WebUtilities;

namespace CommonLibraries.Accounts.Services.Login;

/// <summary>Where the browser goes after a login at a provider or with a Windows account. That is always this application.</summary>
internal sealed class ReturnAddresses(PublicAddress address)
{
    private const string StartPage = "/";
    private const string SignInPage = "/sign-in";

    // It travels in the state, and providers take addresses of a limited length only.
    private const int LongestPath = 1000;

    /// <summary>
    /// The path, or that of the start page when it does not lead into this application. A link on another site can have anything here.
    /// </summary>
    public static string PathOf(string? returnUrl) =>
        returnUrl is ['/', ..] && returnUrl.Length <= LongestPath && RedirectHttpResult.IsLocalUrl(returnUrl) ? returnUrl : StartPage;

    /// <summary>The full address of a path from <see cref="PathOf"/>. With the site in front, no path can lead to another site.</summary>
    public string Of(HttpRequest request, string path) => new Uri(address.Of(request) + path).AbsoluteUri;

    /// <summary>The page that tells the person what went wrong.</summary>
    /// <param name="request">The request.</param>
    /// <param name="provider">The name of the provider, or <c>windows</c>.</param>
    /// <param name="error">What went wrong.</param>
    /// <param name="path">The path from <see cref="PathOf"/> where the person wanted to go.</param>
    /// <param name="isLinking">True when the person is signed in already, and began on the page of <paramref name="path"/>.</param>
    public string OfError(HttpRequest request, string provider, ProviderLoginError error, string path, bool isLinking) =>
        Of(request, QueryHelpers.AddQueryString(isLinking ? path : SignInPage, new Dictionary<string, string?>
        {
            ["provider"] = provider,
            ["error"] = JsonNamingPolicy.CamelCase.ConvertName(error.ToString()),
            // Null leaves it out.
            ["returnUrl"] = isLinking || path == StartPage ? null : path
        }));
}
