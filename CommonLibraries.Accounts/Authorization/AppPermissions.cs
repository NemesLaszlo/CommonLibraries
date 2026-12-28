using CommonLibraries.Accounts.Models.Accounts;

namespace CommonLibraries.Accounts.Authorization;

/// <summary>
/// The permissions of the application by name, and what each one includes. The library uses only the names below; all others are
/// the application's own, and nothing here has to change for them.
/// </summary>
internal sealed class AppPermissions
{
    /// <summary>Everybody who is signed in holds it, so it is never stored.</summary>
    public const string Public = "Public";

    /// <summary>Sees the accounts.</summary>
    public const string UserReader = "UserReader";

    /// <summary>Manages accounts that hold nothing but <see cref="Public"/>.</summary>
    public const string UserAdmin = "UserAdmin";

    /// <summary>Includes all others.</summary>
    public const string SuperAdmin = "SuperAdmin";

    // For each permission all that it includes, through any number of steps. Some databases do not tell upper and lower case apart,
    // and environment variables are often written in upper case.
    private readonly Dictionary<string, string[]> _included = new(StringComparer.OrdinalIgnoreCase);

    private AppPermissions(IReadOnlyList<string> all) => All = all;

    /// <summary>All permissions, in the order of the enum.</summary>
    public IReadOnlyList<string> All { get; }

    /// <summary>Reads and checks the enum and the tree of an application.</summary>
    /// <param name="tree">For each permission except <see cref="SuperAdmin"/>, those it includes directly.</param>
    /// <exception cref="ArgumentException">The permissions cannot be used; the message has a sentence for each reason.</exception>
    public static AppPermissions Of<TPermission>(IReadOnlyDictionary<TPermission, TPermission[]> tree) where TPermission : struct, Enum
    {
        var permissions = new AppPermissions(Enum.GetNames<TPermission>());
        stopFor(problemsOfNames<TPermission>(permissions.All));
        permissions.Require(Public, UserReader, UserAdmin, SuperAdmin);
        var direct = tree.ToDictionary(p => p.Key.ToString(), p => (p.Value ?? []).Select(i => i.ToString()).ToArray());
        stopFor(problemsOfTree(permissions.All, direct));
        stopFor(circlesOf(direct));
        foreach (var permission in permissions.All)
        {
            var included = permission == SuperAdmin ? [.. permissions.All.Where(p => p != SuperAdmin)] : reachedFrom(permission, direct);
            permissions._included[permission] = [.. permissions.All.Where(included.Contains)];
        }
        return permissions;
    }

    /// <summary>Checks that the application has permissions that a library uses.</summary>
    /// <exception cref="ArgumentException">One is missing.</exception>
    public void Require(params string[] names) => stopFor(names.Except(All).Select(name =>
        $"The permission {name} is missing. The library needs it: add it to the enum and to the tree of permissions."));

    /// <summary>The name as the application writes it, or null when it does not have this permission.</summary>
    public string? Find(string name) => _included.ContainsKey(name) ? All.First(p => p.Equals(name, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>All that a permission of the application includes, without itself, in the order of the enum.</summary>
    public IReadOnlyList<string> IncludedIn(string permission) => _included[permission];

    private static void stopFor(IEnumerable<string> problems)
    {
        if (problems.ToArray() is { Length: > 0 } found)
            throw new ArgumentException(string.Join(' ', found));
    }

    private static IEnumerable<string> problemsOfNames<TPermission>(IReadOnlyList<string> names) where TPermission : struct, Enum
    {
        if (Enum.GetValues<TPermission>().Distinct().Count() < names.Count)
            yield return $"Two permissions of {typeof(TPermission).Name} have the same number, so one could be taken for the other.";
        foreach (var same in names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            yield return $"The permissions {string.Join(" and ", same)} differ only in upper and lower case, which some databases do not tell apart.";
        foreach (var name in names.Where(n => n.Length > AccountPermission.MaxLength))
            yield return $"The name of the permission {name} is longer than {AccountPermission.MaxLength} characters.";
    }

    private static IEnumerable<string> problemsOfTree(IReadOnlyList<string> all, Dictionary<string, string[]> direct)
    {
        // A number that was cast to the enum has no name.
        foreach (var unknown in direct.Keys.Concat(direct.Values.SelectMany(p => p)).Distinct().Except(all))
            yield return $"The tree of permissions has {unknown}, which the enum does not have.";
        foreach (var missing in all.Except(direct.Keys).Where(p => p != SuperAdmin))
            yield return $"The tree of permissions has no line for {missing}. Add one; the list is empty when it includes no other.";
        if (direct.ContainsKey(SuperAdmin))
            yield return $"The tree of permissions has a line for {SuperAdmin}. Remove it: {SuperAdmin} includes all others by itself.";
        foreach (var (permission, _) in direct.Where(p => p.Value.Contains(SuperAdmin)))
            yield return $"The permission {permission} includes {SuperAdmin}, which includes all others. Give {SuperAdmin} to the people instead.";
        if (direct.GetValueOrDefault(Public) is { Length: > 0 })
            yield return $"The permission {Public} includes others, so everybody who is signed in would hold them. Its list has to be empty.";
    }

    private static IEnumerable<string> circlesOf(Dictionary<string, string[]> direct) =>
        direct.Keys.Where(p => reachedFrom(p, direct).Contains(p)).ToArray() is { Length: > 0 } circle
            ? [$"Permissions include each other in a circle: {string.Join(", ", circle)}. Take one of them out of the list of another."]
            : [];

    /// <summary>What a permission includes through any number of steps; itself only when there is a circle.</summary>
    private static HashSet<string> reachedFrom(string permission, Dictionary<string, string[]> direct)
    {
        var reached = new HashSet<string>();
        var next = new Stack<string>(direct[permission]);
        while (next.TryPop(out var included))
            if (reached.Add(included))
                foreach (var further in direct[included])
                    next.Push(further);
        return reached;
    }
}
