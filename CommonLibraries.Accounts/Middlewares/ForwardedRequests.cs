using System.Net;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Middlewares;

/// <summary>Believes the forwarded headers of trusted proxies, and tells when somebody else sends them.</summary>
internal sealed class ForwardedRequests(IOptions<HttpSettings> settings, ILogger<ForwardedRequests> log)
{
    private readonly TrustedProxies _proxies = new(settings.Value.TrustedProxies ?? []);
    private readonly FirstTimes _warned = new();

    public void Use(IApplicationBuilder app) =>
        // ASP.NET Core believes everybody when its lists are empty, and connections without an address always. So it sees only
        // requests that are known to come from a proxy.
        app.UseWhen(isFromProxy, proxied => proxied.UseForwardedHeaders(optionsFor(_proxies)));

    /// <summary>True when the request has a header of a proxy. Those of trusted proxies are gone once they were read.</summary>
    public static bool IsForwarded(HttpRequest request) => request.Headers.Keys.Any(isForwarding);

    private bool isFromProxy(HttpContext context)
    {
        var sender = context.Connection.RemoteIpAddress;
        if (_proxies.Contains(sender))
            return true;
        if (IsForwarded(context.Request))
            warn(sender);
        return false;
    }

    private void warn(IPAddress? sender)
    {
        if (!_warned.IsFirst(sender?.ToString() ?? ""))
            return;
        if (sender == null)
            log.LogWarning("Forwarded headers from a connection without an address, such as a Unix socket, are ignored. All visitors count " +
                "as one address, so wrong passwords of one can make the others wait. Let the proxy connect over TCP, for example to " +
                "127.0.0.1, and add the address that it comes from to HttpSettings:TrustedProxies");
        else
            log.LogWarning("Forwarded headers from {Sender} are ignored, because it is not a known proxy. All its visitors count as one " +
                "address, so wrong passwords of one can make the others wait. If it is a proxy of this application, add it to " +
                "HttpSettings:TrustedProxies; if not, somebody tried to hide their address, and nothing has to be done", sender);
    }

    private static bool isForwarding(string header) => header.Equals("Forwarded", StringComparison.OrdinalIgnoreCase)
        || header.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase);

    private static ForwardedHeadersOptions optionsFor(TrustedProxies proxies)
    {
        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost,
            // As many proxies as are trusted: reading stops at the first address that is not.
            ForwardLimit = null
        };
        // This computer is on the lists from the start.
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        proxies.Addresses.ForEach(options.KnownProxies.Add);
        proxies.Networks.ForEach(options.KnownIPNetworks.Add);
        return options;
    }
}
