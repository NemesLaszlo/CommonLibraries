namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>What the command <c>accounts make-admin</c> did.</summary>
/// <param name="UserName">The name of the account, as it is stored.</param>
/// <param name="WasAdministrator">The account was an administrator before.</param>
/// <param name="WasDisabled">The account was disabled, and is enabled now.</param>
/// <param name="SwitchedOff">The setting without which the user cannot sign in, or null.</param>
internal sealed record MadeAdministrator(string UserName, bool WasAdministrator, bool WasDisabled, string? SwitchedOff);
