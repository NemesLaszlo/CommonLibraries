using System.Security.Cryptography;
using CommonLibraries.AspNetCore.SecurityHeaders;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries;

/// <summary>Names used with the security headers.</summary>
public static class SecurityHeadersHelpers
{
    /// <summary>Where a page finds the nonce of the request: <c>HttpContext.Items[SecurityHeadersHelpers.NonceItemKey]</c>.</summary>
    public const string NonceItemKey = "csp-nonce";

    internal const string NoncePlaceholder = "{nonce}";
}

public partial class CommonServicesBuilder
{
    /// <summary>Registers the security headers, and turns off Kestrel's <c>Server</c> header.</summary>
    public void AddSecurityHeaders(Action<SecurityHeadersSettings> configure)
    {
        services.Configure(configure);
        services.Configure<KestrelServerOptions>(kestrel => kestrel.AddServerHeader = false);
    }

    /// <summary>
    /// Registers the security headers from the section <c>SecurityHeaders</c>. Its names are those of
    /// <see cref="SecurityHeadersSettings"/>.
    /// </summary>
    public void AddSecurityHeaders(IConfiguration configuration, Action<SecurityHeadersSettings>? configure = null) =>
        AddSecurityHeaders(settings =>
        {
            configuration.GetSection("SecurityHeaders").Bind(settings);
            configure?.Invoke(settings);
        });
}

public partial class CommonInitBuilder
{
    /// <summary>
    /// Adds the security headers to every response. Goes first, so the responses of the other middleware get them too; only
    /// <c>UseAccounts</c> goes before it, and what that refuses is answered without them. A request that fails without any exception
    /// handler is answered by the server itself, also without these headers.
    /// </summary>
    public void UseSecurityHeaders()
    {
        var settings = builder.ApplicationServices.GetRequiredService<IOptions<SecurityHeadersSettings>>().Value;
        UseSecurityHeaders(_ => settings);
    }

    /// <summary>Adds security headers that may differ from request to request.</summary>
    public void UseSecurityHeaders(Func<HttpContext, SecurityHeadersSettings> getSettings) =>
        builder.Use((context, next) =>
        {
            // Now, because the page needs the nonce.
            var headers = headersFor(context, getSettings(context));
            // At the last moment, because an exception handler clears the headers that are already there.
            context.Response.OnStarting(() =>
            {
                foreach (var (name, value) in headers)
                    context.Response.Headers.TryAdd(name, value);
                return Task.CompletedTask;
            });
            return next(context);
        });

    private static List<(string Name, string Value)> headersFor(HttpContext context, SecurityHeadersSettings settings)
    {
        var headers = new List<(string, string)>();
        foreach (var header in settings.All.Where(h => h.Enabled))
        {
            var value = header.ValueFor(context);
            if (value?.Contains(SecurityHeadersHelpers.NoncePlaceholder, StringComparison.Ordinal) == true)
                value = value.Replace(SecurityHeadersHelpers.NoncePlaceholder, nonceOf(context), StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(value))
                headers.Add((header.HeaderName, value));
        }
        return headers;
    }

    private static string nonceOf(HttpContext context)
    {
        if (context.Items[SecurityHeadersHelpers.NonceItemKey] is not string nonce)
            context.Items[SecurityHeadersHelpers.NonceItemKey] = nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        return nonce;
    }
}
