namespace CommonLibraries.Accounts.Models.Login;

/// <summary>
/// What went wrong in a login at Microsoft, Google or Okta, or with a Windows account. The browser comes back to the page <c>/sign-in</c>
/// of the application, whose address then has <c>error</c> with one of these values in camel case, <c>provider</c> with the name of the
/// provider or <c>windows</c>, and <c>returnUrl</c> when the person wanted to go somewhere. Example:
/// <c>/sign-in?provider=google&amp;error=canceled</c>. Somebody who was signed in and wanted to link the login comes back to the page where
/// they began, with <c>provider</c> and <c>error</c> in the same way. The log says more. With <see cref="EmailTaken"/> the person is signed
/// in, so the page can also offer to go on.
/// </summary>
public enum ProviderLoginError
{
    /// <summary>
    /// The person went back, or the provider did not let them into this application. They can try again. With a Windows account: the
    /// browser did not send it, or it was not accepted.
    /// </summary>
    Canceled,

    /// <summary>It took too long, or it was begun in another browser. They can try again.</summary>
    Expired,

    /// <summary>The provider or the directory of the company does not answer now. They can try again later, or sign in another way.</summary>
    Unavailable,

    /// <summary>The provider refuses the application itself. An administrator has to look at its settings.</summary>
    Refused,

    /// <summary>The answer of the provider cannot be trusted or used. An administrator has to look at the log.</summary>
    Failed,

    /// <summary>The application does not offer this provider, or not any more.</summary>
    NotEnabled,

    /// <summary>
    /// The person has no account here, and only people with an account can use this login. They can sign in another way, and then link
    /// it.
    /// </summary>
    NewUsersNotAllowed,

    /// <summary>There is no administrator yet. The form on the sign-in page has to be sent first.</summary>
    SetupNotDone,

    /// <summary>The account is disabled, here or in the directory of the company, or that has not answered for too long.</summary>
    AccountDisabled,

    /// <summary>
    /// The person is signed in with a new account. But it has no email address, because another account has this one. If that account
    /// belongs to the same person, they can sign in there and link the login.
    /// </summary>
    EmailTaken,

    /// <summary>The login was not linked, because it belongs to another account.</summary>
    LinkedToAnotherAccount,

    /// <summary>The login was not linked, because the account has another one of this provider. It has to be removed first.</summary>
    AlreadyLinked,

    /// <summary>The Windows account is not one of those that can sign in here, for example because it is from another domain.</summary>
    UnknownWindowsAccount
}
