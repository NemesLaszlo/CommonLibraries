namespace CommonLibraries.Accounts.Settings;

/// <summary>
/// The login with the Windows account of the computer. The users come from the Active Directory in <c>Directory</c>. The settings sample
/// says how to prepare the server and the browsers. Kerberos, IIS and a real domain were not tried yet.
/// </summary>
internal class WindowsLoginSettings
{
    /// <summary>True to accept this login; false by default.</summary>
    public bool Enabled { get; set; }

    /// <summary>The DNS name of the domain, such as <c>corp.example.com</c>; needed when this login is on. Users of other domains are refused.</summary>
    public string? Domain { get; set; }

    /// <summary>
    /// Says that the reverse proxy gives each user a connection of their own to the application. Otherwise one user would get
    /// the login of another, so this login is refused behind a proxy. False by default.
    /// </summary>
    public bool ProxyKeepsConnections { get; set; }
}
