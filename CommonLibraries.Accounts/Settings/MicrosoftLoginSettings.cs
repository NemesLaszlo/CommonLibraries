namespace CommonLibraries.Accounts.Settings;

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
