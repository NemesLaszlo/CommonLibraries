using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Accounts.Services.Sessions;

/// <summary>
/// The session cookie. It has the name of the application, because browsers send the cookies of one port to all others of the
/// host. On HTTPS the name begins with <c>__Host-</c>: browsers then accept it only from this very host, so a neighbor such as
/// <c>other.example.com</c> cannot set it.
/// </summary>
internal sealed class SessionCookie(ApplicationName application, PublicAddress address, ILogger<SessionCookie> log) : ICookieManager
{
    private int _hasWarned;

    /// <summary>True when the request has the cookie, valid or not.</summary>
    public bool IsIn(HttpRequest request) => request.Cookies.ContainsKey(nameFor(request));

    public string? GetRequestCookie(HttpContext context, string key) => context.Request.Cookies[nameFor(context.Request)];

    public void AppendResponseCookie(HttpContext context, string key, string? value, CookieOptions options)
    {
        context.Response.Cookies.Append(nameFor(context.Request), value ?? "", forAddress(context.Request, options));
        if (!options.Secure && PublicAddress.SeemsToBeHttps(context.Request) && Interlocked.Exchange(ref _hasWarned, 1) == 0)
            log.LogWarning("The session cookie is not marked as Secure, because the request came here without HTTPS, although the browser seems " +
                "to use it. So a browser would also send the cookie without encryption, where others can read it. Set HttpSettings:PublicUrl " +
                "to the address that people type, with https, or name the proxy in HttpSettings:TrustedProxies");
    }

    public void DeleteCookie(HttpContext context, string key, CookieOptions options) =>
        context.Response.Cookies.Delete(nameFor(context.Request), forAddress(context.Request, options));

    private string nameFor(HttpRequest request) => $"{(address.IsHttps(request) ? "__Host-" : "")}{application.Value.ToLowerInvariant()}-session";

    private CookieOptions forAddress(HttpRequest request, CookieOptions options)
    {
        // The proxy may speak HTTP to the application, so the address counts and not the connection.
        options.Secure = address.IsHttps(request);
        return options;
    }
}
