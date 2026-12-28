using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CommonLibraries.Accounts.Database;

internal static class ContextExtensions
{
    /// <summary>Forgets rows that a failed save left behind. Otherwise the next save would try them again.</summary>
    public static void ForgetChanges(this IDbContext db) => db.ContextOf().ChangeTracker.Clear();

    /// <summary>The context itself, for what the interface does not have.</summary>
    public static DbContext ContextOf(this IDbContext db) => db.Database.GetService<ICurrentDbContext>().Context;
}
