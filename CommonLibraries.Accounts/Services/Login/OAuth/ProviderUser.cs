namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>Somebody who has signed in at a provider.</summary>
/// <param name="Provider">The provider, by the name in its address: <c>microsoft</c>, <c>google</c>, <c>okta</c>.</param>
/// <param name="Issuer">Who vouches for <paramref name="Subject"/>. At Microsoft the id of the tenant.</param>
/// <param name="Subject">The id of the person there. It never changes, and nobody else ever gets it.</param>
/// <param name="UserName">A suggestion for the user name, if there is one. It can be taken, or have characters that are not allowed.</param>
/// <param name="DisplayName">The name to show, if there is one.</param>
/// <param name="Email">The email address, if there is one. It tells nobody apart.</param>
/// <param name="IsEmailConfirmed">
/// True when the provider vouches that the address belongs to the person now. Otherwise it is only something to fill in.
/// </param>
internal sealed record ProviderUser(string Provider, string Issuer, string Subject, string? UserName, string? DisplayName, string? Email,
    bool IsEmailConfirmed);
