namespace CommonLibraries.Accounts.Settings;

/// <summary>One provider.</summary>
internal class ProviderLoginSettings
{
    /// <summary>True to accept this login; false by default. Then the id and the secret are needed.</summary>
    public bool Enabled { get; set; }

    /// <summary>The id of the application at the provider, which calls it the client id.</summary>
    public string? AppId { get; set; }

    /// <summary>The secret of the application at the provider, which calls it the client secret.</summary>
    public string? AppSecret { get; set; }

    /// <summary>
    /// True to give everybody whom the provider knows an account. False (default) lets only linked accounts sign in. Without local
    /// accounts, the first person of a new application gets one anyway, as its administrator.
    /// </summary>
    public bool AllowNewUsers { get; set; }
}
