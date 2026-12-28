namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>What can happen to an account. One change is one event.</summary>
public enum AccountEventKind
{
    /// <summary>The account was created as the first administrator. There is no <see cref="Created"/> besides.</summary>
    FirstAdministrator,

    /// <summary>The account was created.</summary>
    Created,

    /// <summary>An administrator disabled the account.</summary>
    Disabled,

    /// <summary>An administrator enabled the account again.</summary>
    Enabled,

    /// <summary>The account is being deleted. Its row is still there, the rows of the application are gone.</summary>
    Deleted,

    /// <summary>The permissions changed.</summary>
    PermissionsChanged,

    /// <summary>An administrator made a link to a new password.</summary>
    PasswordResetByAdministrator,

    /// <summary>
    /// Somebody entered wrong passwords for this account until they had to wait. It comes once, with the last wrong password, and
    /// never for a name without an account.
    /// </summary>
    SignInBlocked,

    /// <summary>The command <c>accounts make-admin</c> made the account an administrator.</summary>
    MadeAdministrator,

    /// <summary>The user linked a login at Microsoft, Google or Okta, and can sign in with it from now on.</summary>
    LoginLinked,

    /// <summary>
    /// A linked login was removed: by the user, or by a link to a new password, when that is the first proof who owns the mailbox. Then there
    /// is one event for each login, and no <see cref="AccountEvent.ActorId"/>.
    /// </summary>
    LoginUnlinked
}
