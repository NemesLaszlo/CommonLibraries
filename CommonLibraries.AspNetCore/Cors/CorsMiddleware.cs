using System.Globalization;
using CommonLibraries.AspNetCore.Cors.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.AspNetCore.Cors;

internal sealed class CorsMiddleware(RequestDelegate next)
{
    private const int DefaultMaxAgeSeconds = 3600;

    // ASP.NET Core refuses to run an endpoint with ICorsMetadata unless a CORS middleware left this mark.
    private const string HandledMark = "__CorsMiddlewareWithEndpointInvoked";

    public async Task InvokeAsync(HttpContext context, IOptions<CorsHeaders> defaults)
    {
        var endpoint = context.GetEndpoint();
        CorsHeaders? rules = null;
        foreach (var handler in context.RequestServices.GetServices<ICorsHandler>())
            if (endpoint?.Metadata.Any(m => handler.AttributeType.IsInstanceOfType(m)) == true)
                rules = (rules ?? new CorsHeaders()).Merge(await handler.Process(context, defaults.Value));
        rules ??= defaults.Value;

        // At the last moment, because an exception handler clears the headers that are already there.
        context.Response.OnStarting(() =>
        {
            write(context, rules);
            return Task.CompletedTask;
        });
        context.Items[HandledMark] = true;
        if (isPreflight(context.Request))
        {
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }
        await next(context);
    }

    private static bool isPreflight(HttpRequest request) => HttpMethods.IsOptions(request.Method)
        && request.Headers.Origin.Count > 0 && request.Headers.AccessControlRequestMethod.Count > 0;

    private static void write(HttpContext context, CorsHeaders rules)
    {
        if (rules.AllowOrigins is not { Length: > 0 } origins)
            return;
        var headers = context.Response.Headers;
        var anyOrigin = origins.Contains("*");
        if (!anyOrigin)
            headers.Append("Vary", "Origin");
        // The header holds one origin only, so the caller's own is sent back when it is on the list.
        var origin = context.Request.Headers.Origin.ToString();
        if (origin.Length == 0 || !(anyOrigin || origins.Contains(origin, StringComparer.OrdinalIgnoreCase)))
            return;
        headers.AccessControlAllowOrigin = anyOrigin ? "*" : origin;
        // Browsers refuse credentials together with "*", on purpose: any site could then act for the user.
        if (rules.AllowCredentials && !anyOrigin)
            headers.AccessControlAllowCredentials = "true";
        if (!isPreflight(context.Request))
            return;
        headers.AccessControlAllowMethods = allowed(rules.AllowMethods, "Access-Control-Request-Method");
        headers.AccessControlAllowHeaders = allowed(rules.AllowHeaders, "Access-Control-Request-Headers");
        headers.AccessControlMaxAge = (rules.MaxAgeSeconds > 0 ? rules.MaxAgeSeconds : DefaultMaxAgeSeconds)
            .ToString(CultureInfo.InvariantCulture);

        // Browsers read "*" as a name when the call has credentials, so what they ask for is sent back instead.
        string? allowed(string[]? list, string requestHeader)
        {
            if (list is not { Length: > 0 })
                return null;
            if (!list.Contains("*"))
                return string.Join(", ", list);
            headers.Append("Vary", requestHeader);
            return context.Request.Headers[requestHeader];
        }
    }
}
