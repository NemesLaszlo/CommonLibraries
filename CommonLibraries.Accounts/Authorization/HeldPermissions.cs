using CommonLibraries.Accounts.Middlewares;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Accounts.Authorization;

/// <summary>Works out what an account may do from what the database has for it.</summary>
internal sealed class HeldPermissions(AppPermissions permissions, ILogger<HeldPermissions> log)
{
    private readonly FirstTimes _warned = new();

    /// <summary>
    /// The stored permissions, all that they include, and <see cref="AppPermissions.Public"/>, in the order of the enum. A name that
    /// the application does not have any more gives nothing.
    /// </summary>
    public string[] Of(IEnumerable<string> stored)
    {
        var held = new HashSet<string> { AppPermissions.Public };
        foreach (var name in stored)
            if (permissions.Find(name) is { } permission)
            {
                held.Add(permission);
                held.UnionWith(permissions.IncludedIn(permission));
            }
            else if (_warned.IsFirst(name))
                log.LogWarning("Accounts have the permission {Permission}, which the application does not know, so it gives them nothing. " +
                    "When it was renamed, give the new one on the page of the users, or change the name in the table AccountPermissions", name);
        return [.. permissions.All.Where(held.Contains)];
    }
}
