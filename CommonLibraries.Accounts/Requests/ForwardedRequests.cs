using System.Collections.Concurrent;
using System.Net;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Requests;

/// <summary>Believes the forwarded headers of trusted proxies, and tells when somebody else sends them.</summary>
internal sealed class ForwardedRequests(IOptions<LoginSettings> settings, ILogger<ForwardedRequests> log)
{
    // Anybody can send the headers, so what is remembered needs an end.
    private const int MostWarnings = 100;

    private readonly TrustedProxies _proxies = new(settings.Value.TrustedProxies ?? []);
    private readonly ConcurrentDictionary<string, bool> _warned = new();

    public void Use(IApplicationBuilder app) =>
        // ASP.NET Core believes everybody when its lists are empty, and connections without an address always. So it sees only
        // requests that are known to come from a proxy.
        app.UseWhen(isFromProxy, proxied => proxied.UseForwardedHeaders(optionsFor(_proxies)));

    private bool isFromProxy(HttpContext context)
    {
        var sender = context.Connection.RemoteIpAddress;
        if (_proxies.Contains(sender))
            return true;
        if (context.Request.Headers.Keys.Any(isForwarding))
            warn(sender);
        return false;
    }

    private void warn(IPAddress? sender)
    {
        var name = sender?.ToString() ?? "a connection without an address";
        if (_warned.Count < MostWarnings && _warned.TryAdd(name, true))
            log.LogWarning("Forwarded headers from {Sender} are ignored, because it is not a known proxy. All its visitors count as one " +
                "address, so wrong passwords of one can make the others wait. If it is a proxy of this application, add it to " +
                "LoginSettings:TrustedProxies; if not, somebody tried to hide their address, and nothing has to be done", name);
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
