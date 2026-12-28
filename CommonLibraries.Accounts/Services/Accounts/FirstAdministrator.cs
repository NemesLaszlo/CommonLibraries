namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Whether a new account becomes the first administrator.</summary>
internal enum FirstAdministrator
{
    /// <summary>No.</summary>
    Never,

    /// <summary>Yes, or there is no account, as with the form for the setup.</summary>
    Always,

    /// <summary>When there was none before; otherwise it becomes an ordinary account.</summary>
    IfNone
}
