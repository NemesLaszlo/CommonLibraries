using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Requests;

/// <summary>The address under which browsers reach the application.</summary>
internal sealed class PublicAddress(IOptions<LoginSettings> settings)
{
    // Written as browsers write it: the host in lower case and without accents, and no port when it is the usual one.
    private readonly string? _configured = string.IsNullOrWhiteSpace(settings.Value.PublicUrl)
        ? null
        : withoutSlash(asBrowsersWrite(new Uri(settings.Value.PublicUrl)));

    /// <summary>
    /// <c>LoginSettings:PublicUrl</c>, or else what the request says, without a slash at the end. Without the setting the caller
    /// chooses the host: never put the result into an email.
    /// </summary>
    public string Of(HttpRequest request) =>
        _configured ?? withoutSlash(UriHelper.BuildAbsolute(request.Scheme, request.Host, request.PathBase));

    /// <summary>The address without its path, as browsers write it in the header <c>Origin</c>.</summary>
    public string OriginOf(HttpRequest request) =>
        _configured != null ? new Uri(_configured).GetLeftPart(UriPartial.Authority) : $"{request.Scheme}://{request.Host.ToUriComponent()}";

    /// <summary>True when browsers reach the application through HTTPS, also when a proxy speaks HTTP to it.</summary>
    public bool IsHttps(HttpRequest request) => _configured?.StartsWith("https:", StringComparison.Ordinal) ?? request.IsHttps;

    private static string asBrowsersWrite(Uri address) => new UriBuilder(address) { Host = address.IdnHost }.Uri.AbsoluteUri;

    private static string withoutSlash(string address) => address.TrimEnd('/');
}
