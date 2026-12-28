namespace CommonLibraries.Accounts.Settings;

/// <summary>Accounts of the application itself.</summary>
internal class LocalLoginSettings
{
    /// <summary>The name of the section, which is also bound on its own for what changes while the application runs.</summary>
    public const string Section = LoginSettings.Section + ":Local";

    /// <summary>True (default) to let people sign in with a user name and password of the application.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>True (default) when visitors can make an account. When false, only administrators make accounts. A change takes
    /// effect while the application runs.</summary>
    public bool AllowRegistration { get; set; } = true;

    /// <summary>
    /// True when an account works only after its email address was confirmed; false by default. The application has to send emails.
    /// </summary>
    public bool RequireConfirmedEmail { get; set; }
}
