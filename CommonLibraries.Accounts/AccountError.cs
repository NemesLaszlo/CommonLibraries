namespace CommonLibraries;

/// <summary>What can go wrong with an account. The application maps each to a code of its own with <c>MapErrors</c>.</summary>
public enum AccountError
{
    /// <summary>The request needs a signed-in user (401).</summary>
    NotSignedIn,

    /// <summary>The signed-in user may not do this (403).</summary>
    NotAllowed
}
