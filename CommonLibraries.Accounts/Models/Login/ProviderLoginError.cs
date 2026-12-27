namespace CommonLibraries.Accounts.Models.Login;

/// <summary>
/// Why nobody was signed in at Microsoft, Google or Okta. The browser comes back to the page <c>/sign-in</c> of the application, whose
/// address then has <c>error</c> with one of these values in camel case, <c>provider</c> with the name of the provider, and
/// <c>returnUrl</c> when the person wanted to go somewhere. Example: <c>/sign-in?provider=google&amp;error=canceled</c>. Somebody who
/// was signed in and wanted to link the login comes back to the page where they began, with <c>provider</c> and <c>error</c> in the same
/// way. The log says more.
/// </summary>
public enum ProviderLoginError
{
    /// <summary>The person went back, or the provider did not let them into this application. They can try again.</summary>
    Canceled,

    /// <summary>It took too long, or it was begun in another browser. They can try again.</summary>
    Expired,

    /// <summary>The provider does not answer now. They can try again later, or sign in another way.</summary>
    Unavailable,

    /// <summary>The provider refuses the application itself. An administrator has to look at its settings.</summary>
    Refused,

    /// <summary>The answer of the provider cannot be trusted or used. An administrator has to look at the log.</summary>
    Failed,

    /// <summary>The application does not offer this provider, or not any more.</summary>
    NotEnabled
}
