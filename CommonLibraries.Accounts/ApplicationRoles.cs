using CommonLibraries.Accounts.Database;

namespace CommonLibraries.Accounts;

/// <summary>
/// The roles of the application. A new account has none of them, until an administrator, the settings or the directory gives it
/// one; the first administrator gets the role of the administrators.
/// </summary>
public sealed class ApplicationRoles
{
    /// <summary>Names the roles.</summary>
    /// <param name="administrator">The role of those who manage the accounts.</param>
    /// <param name="others">All other roles.</param>
    /// <exception cref="ArgumentException">A name cannot be used, or two are the same.</exception>
    public ApplicationRoles(string administrator, params string[] others)
    {
        Administrator = administrator;
        All = [administrator, .. others];
        // [Authorize(Roles = "...")] splits its text at commas and ignores spaces around a name.
        foreach (var role in All)
            if (string.IsNullOrWhiteSpace(role) || role != role.Trim() || role.Contains(',') || role.Length > AccountRole.MaxLength)
                throw new ArgumentException($"The role '{role}' needs another name: 1 to {AccountRole.MaxLength} characters, without commas " +
                    "and without spaces around it.");
        // Some databases do not tell upper and lower case apart.
        if (All.Distinct(StringComparer.OrdinalIgnoreCase).Count() < All.Count)
            throw new ArgumentException("Two roles have the same name.");
    }

    /// <summary>The role of those who manage the accounts.</summary>
    public string Administrator { get; }

    /// <summary>All roles, that of the administrators first.</summary>
    public IReadOnlyList<string> All { get; }
}
