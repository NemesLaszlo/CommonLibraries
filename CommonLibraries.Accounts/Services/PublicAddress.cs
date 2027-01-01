using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services;

/// <summary>The address under which browsers reach the application.</summary>
internal sealed class PublicAddress(IOptions<HttpSettings> settings)
{
    // Written as browsers write it: the host in lower case and without accents, and no port when it is the usual one.
    private readonly string? _configured = string.IsNullOrWhiteSpace(settings.Value.PublicUrl)
        ? null
        : withoutSlash(asBrowsersWrite(new Uri(settings.Value.PublicUrl)));

    /// <summary>
    /// <c>HttpSettings:PublicUrl</c>, or else what the request says, without a slash at the end. Without the setting the caller
    /// chooses the host: never put the result into an email.
    /// </summary>
    public string Of(HttpRequest request) =>
        _configured ?? withoutSlash(UriHelper.BuildAbsolute(request.Scheme, request.Host, request.PathBase));

    /// <summary>The address without its path, as browsers write it in the header <c>Origin</c>.</summary>
    public string OriginOf(HttpRequest request) =>
        _configured != null ? new Uri(_configured).GetLeftPart(UriPartial.Authority) : $"{request.Scheme}://{request.Host.ToUriComponent()}";

    /// <summary>True when browsers reach the application through HTTPS, also when a proxy speaks HTTP to it.</summary>
    public bool IsHttps(HttpRequest request) => _configured?.StartsWith("https:", StringComparison.Ordinal) ?? request.IsHttps;

    /// <summary>
    /// True when the browser, or a proxy that the settings do not name, says that the browser uses HTTPS. Anybody can send these headers, so
    /// this is good for a warning only.
    /// </summary>
    public static bool SeemsToBeHttps(HttpRequest request) => isPageWithHttps(request)
        || request.Headers["X-Forwarded-Proto"].ToString().StartsWith("https", StringComparison.OrdinalIgnoreCase)
        || request.Headers["Forwarded"].ToString().Contains("proto=https", StringComparison.OrdinalIgnoreCase);

    private static bool isPageWithHttps(HttpRequest request)
    {
        var page = request.Headers.Origin.ToString();
        // The proxy can have sent another host than the browser. Then the browser still says that the page is one of this application.
        var isOwnPage = request.Headers["Sec-Fetch-Site"] == "same-origin" || page == $"https://{request.Host.ToUriComponent()}";
        return isOwnPage && page.StartsWith("https://", StringComparison.Ordinal);
    }

    private static string asBrowsersWrite(Uri address) => new UriBuilder(address) { Host = address.IdnHost }.Uri.AbsoluteUri;

    private static string withoutSlash(string address) => address.TrimEnd('/');
}
