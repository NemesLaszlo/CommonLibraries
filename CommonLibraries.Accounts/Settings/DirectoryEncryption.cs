namespace CommonLibraries.Accounts.Settings;

/// <summary>How the connection to the directory is protected.</summary>
internal enum DirectoryEncryption
{
    /// <summary>Encrypted from the start (LDAPS). The right choice for most servers.</summary>
    Ldaps,

    /// <summary>
    /// Begins without encryption and switches it on before a name or password is sent, for servers that offer only this.
    /// </summary>
    StartTls,

    /// <summary>
    /// Not at all: everybody on the way can read the passwords. Only for tests; the log warns at every start.
    /// </summary>
    None
}
