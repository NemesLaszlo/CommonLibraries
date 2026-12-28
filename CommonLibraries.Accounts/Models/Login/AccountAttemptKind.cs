namespace CommonLibraries.Accounts.Models.Login;

/// <summary>What was tried. The numbers are stored.</summary>
public enum AccountAttemptKind
{
    /// <summary>A login to a local account that failed.</summary>
    LocalLogin = 0,

    /// <summary>A login to the directory that failed.</summary>
    DirectoryLogin = 1,

    /// <summary>A registration.</summary>
    Registration = 2,

    /// <summary>A request for a new password.</summary>
    PasswordReset = 3,

    /// <summary>A request to confirm an email address.</summary>
    EmailConfirmation = 4
}
