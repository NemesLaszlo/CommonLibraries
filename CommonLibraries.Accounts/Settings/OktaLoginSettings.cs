namespace CommonLibraries.Accounts.Settings;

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
