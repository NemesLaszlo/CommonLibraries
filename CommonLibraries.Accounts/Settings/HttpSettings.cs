namespace CommonLibraries.Accounts.Settings;

/// <summary>
/// The part of the section <c>HttpSettings</c> that accounts need: how requests reach the application. Changes need a restart.
/// </summary>
internal class HttpSettings
{
    /// <summary>The name of the section.</summary>
    public const string Section = "HttpSettings";

    /// <summary>
    /// The address under which browsers reach the application, with <c>http://</c> or <c>https://</c>, such as
    /// <c>https://app.example.com</c>. Empty by default: the address of each request is used. Emails need it, because a caller can
    /// forge the address of a request.
    /// </summary>
    public string? PublicUrl { get; set; }

    /// <summary>
    /// The reverse proxies, as addresses such as <c>10.20.30.4</c> or ranges such as <c>10.20.30.0/28</c>. A range may hold proxies
    /// only: every other computer in it could claim any address. The headers <c>X-Forwarded-For</c>, <c>X-Forwarded-Proto</c> and
    /// <c>X-Forwarded-Host</c> count from these only. Empty by default: they count from nobody.
    /// </summary>
    public string[]? TrustedProxies { get; set; }
}
