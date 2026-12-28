namespace CommonLibraries;

/// <summary>What can go wrong with an account. The application gives each a code of its own when it registers the accounts.</summary>
public enum AccountError
{
    /// <summary>The request needs a signed-in user (401).</summary>
    NotSignedIn,

    /// <summary>The user or the site may not do this (403).</summary>
    NotAllowed,

    /// <summary>The application needs its own fields about the user first (403).</summary>
    ProfileIncomplete,

    /// <summary>There is no such thing, or it belongs to somebody else (404).</summary>
    NotFound,

    /// <summary>
    /// The input does not fit (400). An application that checks the input itself, with <c>SetInvalidInputHandler</c>, does not get
    /// this.
    /// </summary>
    InvalidInput,

    /// <summary>
    /// The user name or the password is not right, or the client has to wait after too many wrong ones (400). The answer does not
    /// tell which of them it is.
    /// </summary>
    WrongPassword,

    /// <summary>The link of an email was used before, is too old, or does not belong to the address any more (400).</summary>
    InvalidToken,

    /// <summary>The password is right, but the email address has to be confirmed first (403).</summary>
    EmailNotConfirmed,

    /// <summary>Another account has this user name (409).</summary>
    UserNameTaken,

    /// <summary>Another account has confirmed this email address (409).</summary>
    EmailTaken,

    /// <summary>Too many registrations or requests for emails from this client; it has to wait (429).</summary>
    TooManyRequests,

    /// <summary>This is the last administrator, and there has to be one (409).</summary>
    LastAdministrator,

    /// <summary>
    /// The account has no password here, and the user signed in more than five minutes ago (403). After a new sign-in it works.
    /// </summary>
    SignInAgain,

    /// <summary>
    /// The account was not deleted, because others changed what belongs to it at the same moment (409). Nothing is lost, and a new try can work.
    /// </summary>
    DeletionBusy,

    /// <summary>The LDAP server or Active Directory does not answer (503). Other logins work.</summary>
    DirectoryUnavailable
}
