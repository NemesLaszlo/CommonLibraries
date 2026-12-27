namespace CommonLibraries.Accounts.Settings;

/// <summary>The section <c>LoginSettings:OAuthSettings</c>: the login at a provider, through OpenID Connect.</summary>
internal class OAuthLoginSettings
{
    /// <summary>
    /// How long somebody stays signed in, also when they use the application all the time; 12 hours by default, longer than zero. A
    /// provider does not tell when a user is gone, so they have to sign in there again.
    /// </summary>
    public TimeSpan SessionDuration { get; set; } = TimeSpan.FromHours(12);

    /// <summary>Accounts of Microsoft Entra ID.</summary>
    public MicrosoftLoginSettings Microsoft { get; set; } = new();

    /// <summary>Accounts of Google.</summary>
    public ProviderLoginSettings Google { get; set; } = new();

    /// <summary>Accounts of Okta. Only an application that calls <c>AllowCompanyLogins</c> has them.</summary>
    public OktaLoginSettings Okta { get; set; } = new();

    /// <summary>The providers that are switched on: their name in addresses, and that of their settings.</summary>
    internal IEnumerable<(string Name, string Setting, ProviderLoginSettings Settings)> EnabledProviders =>
        new (string Name, string Setting, ProviderLoginSettings Settings)[]
        {
            ("microsoft", nameof(Microsoft), Microsoft),
            ("google", nameof(Google), Google),
            ("okta", nameof(Okta), Okta)
        }.Where(p => p.Settings.Enabled);
}

/// <summary>One provider.</summary>
internal class ProviderLoginSettings
{
    /// <summary>True to accept this login; false by default. Then the id and the secret are needed.</summary>
    public bool Enabled { get; set; }

    /// <summary>The id of the application at the provider, which calls it the client id.</summary>
    public string? AppId { get; set; }

    /// <summary>The secret of the application at the provider, which calls it the client secret.</summary>
    public string? AppSecret { get; set; }

    /// <summary>True to give everybody whom the provider knows an account. False (default) lets only linked accounts sign in.</summary>
    public bool AllowNewUsers { get; set; }
}

/// <summary>Microsoft Entra ID.</summary>
internal class MicrosoftLoginSettings : ProviderLoginSettings
{
    /// <summary>
    /// Whose users may sign in; needed when this login is on. The id of a tenant, such as
    /// <c>00000000-0000-0000-0000-000000000000</c>, takes the users of this tenant only (recommended); <c>organizations</c> those of
    /// all tenants; <c>common</c> those of all tenants and private accounts.
    /// </summary>
    public string? TenantId { get; set; }
}

/// <summary>Okta.</summary>
internal class OktaLoginSettings : ProviderLoginSettings
{
    /// <summary>The address of the organization at Okta, such as <c>https://example.okta.com</c>; needed when this login is on.</summary>
    public string? OktaDomain { get; set; }

    /// <summary>
    /// The address of an authorization server of its own, such as <c>https://example.okta.com/oauth2/default</c>. Empty by default:
    /// that of the organization, <see cref="OktaDomain"/>.
    /// </summary>
    public string? IssuerUrl { get; set; }
}
