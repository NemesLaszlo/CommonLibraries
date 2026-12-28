using CommonLibraries.Accounts.Models.Login;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Who somebody is in the directory or at a provider. It never changes, as a name and an email address do.</summary>
/// <param name="Provider">The directory, or the name of the provider.</param>
/// <param name="Issuer">Who gave the id.</param>
/// <param name="Subject">The id.</param>
internal sealed record ExternalIdentity(string Provider, string Issuer, string Subject)
{
    /// <summary>What the logins of the directory have as their provider. It is stored, so it never changes.</summary>
    public const string Directory = "directory";

    /// <summary>The unique column that finds the login.</summary>
    public string Key => AccountLogin.IdentityKeyOf(Provider, Issuer, Subject);

    /// <summary>
    /// Somebody in the directory. The server is not a part of it: its address can change, and its people stay the same. Unless the
    /// settings name another attribute, the id is a GUID, which no other directory gives to somebody else.
    /// </summary>
    public static ExternalIdentity OfDirectory(string id) => new(Directory, Directory, id);

    /// <summary>The row that lets this person sign in to an account.</summary>
    public AccountLogin LoginOf(Guid accountId) => new()
    {
        Id = Guid.NewGuid(),
        AccountId = accountId,
        Provider = Provider,
        Issuer = Issuer,
        Subject = Subject,
        IdentityKey = Key
    };
}
