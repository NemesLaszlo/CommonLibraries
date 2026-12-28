using System.Reflection;
using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace CommonLibraries.Accounts.Database;

/// <summary>Finds rows that would refer to an account that is gone.</summary>
internal static class AccountRows
{
    private static readonly MethodInfo hasMethod = typeof(AccountRows).GetMethod(nameof(hasAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>
    /// The columns that have the id of an account: those with a foreign key to it, and those without one whose name ends with
    /// <c>AccountId</c>. Left out are foreign keys that delete or empty their rows by themselves, and columns that may keep it.
    /// </summary>
    public static async Task<string[]> FindRowsOfAsync(this IAccountsDbContext db, Guid accountId, CancellationToken cancelToken)
    {
        var context = db.ContextOf();
        var found = new List<string>();
        foreach (var entity in context.Model.GetEntityTypes().Where(e => !e.IsOwned() && e.GetTableName() != null))
            foreach (var property in entity.GetDeclaredProperties().Where(hasToLetGo))
                if (await (Task<bool>)hasMethod.MakeGenericMethod(entity.ClrType).Invoke(null, [context, property, accountId, cancelToken])!)
                    found.Add($"{entity.GetTableName()}.{property.Name}");
        return [.. found];
    }

    private static bool hasToLetGo(IProperty property)
    {
        if (property.ClrType != typeof(Guid) && property.ClrType != typeof(Guid?))
            return false;
        var keys = property.GetContainingForeignKeys().ToArray();
        return keys.Length == 0
            ? property.Name.EndsWith("AccountId", StringComparison.Ordinal) && !property.MayKeepDeletedAccount()
            : keys.Any(k => k.PrincipalEntityType.ClrType == typeof(Account)
                && k.DeleteBehavior is not (DeleteBehavior.Cascade or DeleteBehavior.SetNull));
    }

    private static Task<bool> hasAsync<TEntity>(DbContext context, IProperty property, Guid accountId, CancellationToken cancelToken)
        where TEntity : class
    {
        var entity = (IEntityType)property.DeclaringType;
        var rows = (entity.HasSharedClrType ? context.Set<TEntity>(entity.Name) : context.Set<TEntity>()).IgnoreQueryFilters();
        var name = property.Name;
        return property.ClrType == typeof(Guid)
            ? rows.AnyAsync(row => EF.Property<Guid>(row, name) == accountId, cancelToken)
            : rows.AnyAsync(row => EF.Property<Guid?>(row, name) == accountId, cancelToken);
    }
}
