using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts;

/// <summary>The address under which browsers reach the application.</summary>
internal sealed class PublicAddress(IOptions<LoginSettings> settings)
{
    // Written as browsers write it: the host in lower case, and no port when it is the usual one.
    private readonly string? _configured = string.IsNullOrWhiteSpace(settings.Value.PublicUrl)
        ? null
        : withoutSlash(new Uri(settings.Value.PublicUrl).AbsoluteUri);

    /// <summary>
    /// <c>LoginSettings:PublicUrl</c>, or else what the request says, without a slash at the end. Without the setting the caller
    /// chooses the host: never put the result into an email.
    /// </summary>
    public string Of(HttpRequest request) =>
        _configured ?? withoutSlash(UriHelper.BuildAbsolute(request.Scheme, request.Host, request.PathBase));

    private static string withoutSlash(string address) => address.TrimEnd('/');
}
