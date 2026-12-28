using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>An account to create.</summary>
/// <param name="UserName">The name to sign in with. The caller has checked how it looks.</param>
internal sealed record NewAccount(string UserName)
{
    /// <summary>Where the user comes from.</summary>
    public AccountSource Source { get; init; }

    /// <summary>The name to show; the user name when empty.</summary>
    public string? DisplayName { get; init; }

    /// <summary>The address. Nobody has proved it yet, so it is not reserved.</summary>
    public string? Email { get; init; }

    /// <summary>The hash of the password, or null when the user has none here.</summary>
    public string? PasswordHash { get; init; }

    /// <summary>True to take a name like it, such as <c>ada-2</c>, when somebody has the name. Otherwise that is an error.</summary>
    public bool TakesFreeName { get; init; }

    /// <summary>What the settings and the directory give to the account from the start.</summary>
    public IReadOnlyList<DirectoryPermission> Permissions { get; init; } = [];
}
