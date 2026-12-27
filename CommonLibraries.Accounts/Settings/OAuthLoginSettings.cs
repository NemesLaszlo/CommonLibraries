namespace CommonLibraries.Accounts.Settings;

/// <summary>The login at a provider, through OpenID Connect.</summary>
public class OAuthLoginSettings
{
    /// <summary>
    /// How long somebody stays signed in; 12 hours. It is shorter than for other accounts, because a provider does not tell when
    /// a user is gone.
    /// </summary>
    public TimeSpan SessionDuration { get; set; } = TimeSpan.FromHours(12);

    /// <summary>Accounts of Microsoft Entra ID.</summary>
    public MicrosoftLoginSettings Microsoft { get; set; } = new();

    /// <summary>Accounts of Google.</summary>
    public ProviderLoginSettings Google { get; set; } = new();

    /// <summary>Accounts of Okta.</summary>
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
public class ProviderLoginSettings
{
    /// <summary>True to accept this login.</summary>
    public bool Enabled { get; set; }

    /// <summary>The id of the application at the provider.</summary>
    public string? ClientId { get; set; }

    /// <summary>The secret of the application at the provider.</summary>
    public string? ClientSecret { get; set; }

    /// <summary>True to give everybody whom the provider knows an account. Otherwise only linked accounts can sign in.</summary>
    public bool AllowNewUsers { get; set; }
}

/// <summary>Microsoft Entra ID.</summary>
public class MicrosoftLoginSettings : ProviderLoginSettings
{
    /// <summary>The tenant whose users may sign in; <c>organizations</c> for all tenants, <c>common</c> for private accounts too.</summary>
    public string? TenantId { get; set; }
}

/// <summary>Okta.</summary>
public class OktaLoginSettings : ProviderLoginSettings
{
    /// <summary>The address of the authorization server, such as <c>https://example.okta.com</c>.</summary>
    public string? Issuer { get; set; }
}
