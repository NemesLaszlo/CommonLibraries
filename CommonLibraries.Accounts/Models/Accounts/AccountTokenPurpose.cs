namespace CommonLibraries.Accounts.Models.Accounts;

/// <summary>What a token is for. The numbers are stored.</summary>
public enum AccountTokenPurpose
{
    /// <summary>Proves that an email address belongs to the user.</summary>
    ConfirmEmail = 0,

    /// <summary>Allows a new password.</summary>
    ResetPassword = 1
}
