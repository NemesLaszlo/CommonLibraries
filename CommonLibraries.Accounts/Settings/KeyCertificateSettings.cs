namespace CommonLibraries.Accounts.Settings;

/// <summary>The certificate that encrypts the keys in the database.</summary>
internal class KeyCertificateSettings
{
    /// <summary>
    /// The file, in the format PKCS #12 (<c>.pfx</c>). It needs an RSA key.
    /// Empty by default: the keys are stored as they are.
    /// </summary>
    public string? Path { get; set; }

    /// <summary>The password of the file; empty by default.</summary>
    public string? Password { get; set; }
}
