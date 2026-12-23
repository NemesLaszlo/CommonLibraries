using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.AspNetCore.SecurityHeaders;

/// <summary>The security headers of the responses. Each one is off until it is enabled, except X-Content-Type-Options.</summary>
public class SecurityHeadersSettings
{
    /// <summary>Strict-Transport-Security: browsers use only HTTPS from now on.</summary>
    public StrictTransportSecuritySettings StrictTransportSecurity { get; } = new();

    /// <summary>Content-Security-Policy: where scripts, styles and other content may come from.</summary>
    public ContentSecurityPolicySettings ContentSecurityPolicy { get; } = new();

    /// <summary>X-Frame-Options: whether other pages may show this one in a frame.</summary>
    public FrameSettings Frame { get; } = new();

    /// <summary>X-Content-Type-Options: browsers do not guess the type of a file.</summary>
    public ContentTypeSettings ContentType { get; } = new();

    /// <summary>Referrer-Policy: what other sites learn about the page a link was on.</summary>
    public ReferrerPolicySettings ReferrerPolicy { get; } = new();

    /// <summary>Permissions-Policy: which browser features the page may use.</summary>
    public PermissionsPolicySettings PermissionsPolicy { get; } = new();

    internal IEnumerable<HeaderSettings> All =>
        [StrictTransportSecurity, ContentSecurityPolicy, Frame, ContentType, ReferrerPolicy, PermissionsPolicy];
}

/// <summary>One response header.</summary>
public abstract class HeaderSettings
{
    /// <summary>True to send the header.</summary>
    public bool Enabled { get; set; }

    internal abstract string HeaderName { get; }

    internal abstract string? ValueFor(HttpContext context);
}

/// <summary>Settings of Strict-Transport-Security. It is sent on HTTPS only; browsers ignore it on HTTP.</summary>
public class StrictTransportSecuritySettings : HeaderSettings
{
    /// <summary>How long browsers remember it; a year by default.</summary>
    public TimeSpan MaxAge { get; set; } = TimeSpan.FromDays(365);

    /// <summary>True to cover the subdomains too.</summary>
    public bool IncludeSubdomains { get; set; }

    /// <summary>True to allow the site on the browsers' built-in lists. Hard to take back.</summary>
    public bool Preload { get; set; }

    internal override string HeaderName => "Strict-Transport-Security";

    internal override string? ValueFor(HttpContext context) => context.Request.IsHttps
        ? string.Create(CultureInfo.InvariantCulture, $"max-age={(long)MaxAge.TotalSeconds}")
            + (IncludeSubdomains ? "; includeSubDomains" : "") + (Preload ? "; preload" : "")
        : null;
}

/// <summary>Settings of Content-Security-Policy.</summary>
public class ContentSecurityPolicySettings : HeaderSettings
{
    /// <summary>
    /// The policy. <c>{nonce}</c> in it becomes a random value for each request, which the page reads from
    /// <c>HttpContext.Items[SecurityHeadersHelpers.NonceItemKey]</c>.
    /// </summary>
    public string Value { get; set; } = "default-src 'self'";

    /// <summary>Builds the policy of one request, in place of <see cref="Value"/>.</summary>
    public Func<HttpContext, string>? GetValue { get; set; }

    internal override string HeaderName => "Content-Security-Policy";

    internal override string ValueFor(HttpContext context) => GetValue?.Invoke(context) ?? Value;
}

/// <summary>Settings of X-Frame-Options. To allow certain sites, use <c>frame-ancestors</c> in the Content-Security-Policy instead.</summary>
public class FrameSettings : HeaderSettings
{
    /// <summary>Who may show the page in a frame; nobody by default.</summary>
    public FrameOptions Value { get; set; } = FrameOptions.Deny;

    internal override string HeaderName => "X-Frame-Options";

    internal override string ValueFor(HttpContext context) => Value == FrameOptions.SameOrigin ? "SAMEORIGIN" : "DENY";
}

/// <summary>Who may show the page in a frame.</summary>
public enum FrameOptions
{
    /// <summary>Nobody.</summary>
    Deny,

    /// <summary>Pages of the same site.</summary>
    SameOrigin
}

/// <summary>Settings of X-Content-Type-Options. Enabled by default.</summary>
public class ContentTypeSettings : HeaderSettings
{
    /// <summary>Creates the settings, enabled.</summary>
    public ContentTypeSettings() => Enabled = true;

    internal override string HeaderName => "X-Content-Type-Options";

    internal override string ValueFor(HttpContext context) => "nosniff";
}

/// <summary>Settings of Referrer-Policy.</summary>
public class ReferrerPolicySettings : HeaderSettings
{
    /// <summary>The policy; <c>no-referrer</c> by default.</summary>
    public string Value { get; set; } = "no-referrer";

    internal override string HeaderName => "Referrer-Policy";

    internal override string ValueFor(HttpContext context) => Value;
}

/// <summary>Settings of Permissions-Policy.</summary>
public class PermissionsPolicySettings : HeaderSettings
{
    /// <summary>The policy. By default every feature is off, except the clipboard for the site itself.</summary>
    public string Value { get; set; } = "accelerometer=(), autoplay=(), camera=(), cross-origin-isolated=(), display-capture=(), " +
        "encrypted-media=(), fullscreen=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), midi=(), payment=(), " +
        "picture-in-picture=(), publickey-credentials-get=(), screen-wake-lock=(), sync-xhr=(), usb=(), web-share=(), " +
        "xr-spatial-tracking=(), clipboard-read=(self), clipboard-write=(self)";

    internal override string HeaderName => "Permissions-Policy";

    internal override string ValueFor(HttpContext context) => Value;
}
