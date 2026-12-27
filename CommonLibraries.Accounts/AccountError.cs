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
    NotFound
}
