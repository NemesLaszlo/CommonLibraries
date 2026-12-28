using CommonLibraries.Accounts.Models.Accounts;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Something that happened to an account. It has ids only: no name, email, password, token or address of a client.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="AccountId">The account it happened to.</param>
public sealed record AccountEvent(AccountEventKind Kind, Guid AccountId)
{
    /// <summary>
    /// The account that did it. Null when nobody was signed in: the command line, the settings, the directory, the code of the
    /// application, or a stranger.
    /// </summary>
    public Guid? ActorId { get; init; }

    /// <summary>The permissions that the account got, without what they include. A new account has its first ones here.</summary>
    public IReadOnlyList<string> PermissionsAdded { get; init; } = [];

    /// <summary>The permissions that the account lost.</summary>
    public IReadOnlyList<string> PermissionsRemoved { get; init; } = [];

    /// <summary>For <see cref="AccountEventKind.PermissionsChanged"/>: who gave or took them.</summary>
    public AccountPermissionSource? PermissionSource { get; init; }

    /// <summary>
    /// For <see cref="AccountEventKind.LoginLinked"/> and <see cref="AccountEventKind.LoginUnlinked"/>: where the login is,
    /// <c>microsoft</c>, <c>google</c> or <c>okta</c>.
    /// </summary>
    public string? Provider { get; init; }
}
