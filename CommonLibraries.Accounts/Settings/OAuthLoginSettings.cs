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
