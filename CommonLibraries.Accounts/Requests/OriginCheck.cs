using CommonLibraries.Accounts.Sessions;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.AspNetCore.Cors.Settings;
using CommonLibraries.AspNetCore.SecurityHeaders;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Requests;

/// <summary>
/// Refuses requests that a page of another site makes with the user's cookie. It believes only what browsers say themselves and a
/// page cannot change: <c>Sec-Fetch-Site</c> and <c>Origin</c>.
/// </summary>
internal sealed class OriginCheck(IOptions<LoginSettings> settings, IOptions<CorsHeaders> cors, PublicAddress address, SessionCookie cookie,
    ErrorResponses responses, ILogger<OriginCheck> log)
{
    private static readonly PathString accounts = "/api/account";

    private readonly PathString[] _hubs = [.. (settings.Value.HubPaths ?? ["/hubs"]).Select(path => new PathString(path.TrimEnd('/')))];

    public void Use(IApplicationBuilder app)
    {
        // A refused request goes no further, so what would add the security headers later is added here.
        var refusal = app.New();
        if (app.ApplicationServices.GetServices<IConfigureOptions<SecurityHeadersSettings>>().Any())
            refusal.Common().UseSecurityHeaders();
        refusal.Run(RefuseAsync);
        var refuse = refusal.Build();
        app.Use((context, next) => isConcerned(context.Request) && !IsAllowed(context.Request) ? refuse(context) : next(context));
    }

    /// <summary>True for a method that changes nothing.</summary>
    public static bool IsReading(HttpRequest request) =>
        HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method);

    /// <summary>True when the request comes from the application's own pages, or from a site in <c>HttpSettings:Cors</c>.</summary>
    public bool IsAllowed(HttpRequest request)
    {
        var site = request.Headers["Sec-Fetch-Site"].ToString();
        if (site == "same-origin")
            return true;
        var origin = request.Headers.Origin.ToString();
        if (origin.Length > 0)
            // "*" is for pages that read public data. No origin looks like that, so it allows nobody here.
            return isSame(origin, address.OriginOf(request)) || cors.Value.AllowOrigins?.Any(allowed => isSame(origin, allowed)) == true;
        // Without HTTPS, browsers send neither header when a page opens an event stream of its own site.
        return site.Length == 0 && HttpMethods.IsGet(request.Method) && isHub(request) && !address.IsHttps(request);
    }

    public Task RefuseAsync(HttpContext context)
    {
        log.LogWarning("A request from another site was refused, so that it cannot act for a signed-in user. If it came from this application, " +
            "nobody can sign in at that address: set LoginSettings:PublicUrl to it, or name the proxy in LoginSettings:TrustedProxies. If it " +
            "came from another site of yours, add that to HttpSettings:Cors:AllowOrigins");
        return responses.WriteAsync(context, AccountError.NotAllowed, "Requests from other sites are not allowed");
    }

    private bool isConcerned(HttpRequest request) => cookie.IsIn(request)
        ? !IsReading(request) || (isHub(request) && !HttpMethods.IsOptions(request.Method))
        // A login needs no cookie: another site could sign its visitor in to an account of its own.
        : HttpMethods.IsPost(request.Method) && request.Path.StartsWithSegments(accounts);

    private bool isHub(HttpRequest request) => _hubs.Any(hub => request.Path.StartsWithSegments(hub));

    private static bool isSame(string origin, string other) => origin.Equals(other, StringComparison.OrdinalIgnoreCase);
}
