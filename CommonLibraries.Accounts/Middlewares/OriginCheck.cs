using CommonLibraries.Accounts.Services;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.AspNetCore.Cors.Settings;
using CommonLibraries.AspNetCore.Filters;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Middlewares;

/// <summary>
/// Refuses requests that a page of another site makes with the user's cookie. It believes only what browsers say themselves and a
/// page cannot change: <c>Sec-Fetch-Site</c> and <c>Origin</c>.
/// </summary>
internal sealed class OriginCheck(IOptions<CorsHeaders> cors, PublicAddress address, SessionCookie cookie, ErrorResponses responses,
    ILogger<OriginCheck> log)
{
    private const int MostOfAddress = 200;

    private static readonly PathString accounts = "/api/account";

    private readonly FirstTimes _warned = new();

    public void Use(IApplicationBuilder app) =>
        app.Use((context, next) => isConcerned(context.Request) && !IsAllowed(context.Request) ? RefuseAsync(context) : next(context));

    /// <summary>True for a method that changes nothing.</summary>
    public static bool IsReading(HttpRequest request) =>
        HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method);

    /// <summary>
    /// True when the request comes from the application's own pages, or from a site in <c>HttpSettings:Cors</c>. With the session
    /// cookie, these sites count only when <c>AllowCredentials</c> is true.
    /// </summary>
    public bool IsAllowed(HttpRequest request)
    {
        if (siteOf(request) == "same-origin")
            return true;
        var origin = originOf(request);
        if (origin.Length == 0)
            return false;
        // "*" is for pages that read public data. No origin looks like that, so it allows nobody here.
        return isSame(origin, address.OriginOf(request)) || ((cors.Value.AllowCredentials || !cookie.IsIn(request))
            && cors.Value.AllowOrigins?.Any(allowed => isSame(origin, allowed)) == true);
    }

    /// <summary>
    /// The same for a SignalR hub, where also a GET matters: browsers let the pages of all sites open a WebSocket and read from it.
    /// Without the cookie, everybody may connect.
    /// </summary>
    public bool IsAllowedForHub(HttpRequest request) => !cookie.IsIn(request) || HttpMethods.IsOptions(request.Method) || IsAllowed(request)
        // Without HTTPS, browsers send neither header when a page opens an event stream of its own site.
        || (HttpMethods.IsGet(request.Method) && siteOf(request).Length == 0 && originOf(request).Length == 0 && !address.IsHttps(request));

    public Task RefuseAsync(HttpContext context)
    {
        var origin = originOf(context.Request) is { Length: > 0 } named ? forLog(named) : "an address that the browser did not name";
        if (_warned.IsFirst(origin))
            log.LogWarning("A request was refused, because its page is at {Origin} and the pages of this application are at {Address}. From there, " +
                "nobody can sign in or change anything. If the first address is the right one for this application, set " +
                "HttpSettings:PublicUrl to it, or name the proxy in HttpSettings:TrustedProxies. If it is another site of yours, add it to " +
                "HttpSettings:Cors:AllowOrigins and set HttpSettings:Cors:AllowCredentials to true. Otherwise a strange site tried to act for " +
                "a user, and nothing has to be done",
                origin, forLog(address.OriginOf(context.Request)));
        return responses.WriteAsync(context, AccountError.NotAllowed, "Requests from other sites are not allowed");
    }

    // A login needs no cookie: another site could sign its visitor in to an account of its own.
    private bool isConcerned(HttpRequest request) => !IsReading(request) &&
        (cookie.IsIn(request) || (HttpMethods.IsPost(request.Method) && request.Path.StartsWithSegments(accounts)));

    private static string siteOf(HttpRequest request) => request.Headers["Sec-Fetch-Site"].ToString();

    private static string originOf(HttpRequest request) => request.Headers.Origin.ToString();

    private static bool isSame(string origin, string other) => origin.Equals(other, StringComparison.OrdinalIgnoreCase);

    // The caller chooses both addresses.
    private static string forLog(string address) =>
        RequestUrlRedactor.EncodeControlCharacters(address.Length > MostOfAddress ? address[..MostOfAddress] : address);
}
