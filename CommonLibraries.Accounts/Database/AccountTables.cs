using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CommonLibraries.Accounts.Database;

/// <summary>What several tables of the accounts have in common.</summary>
internal static class AccountTables
{
    private static readonly ValueConverter<DateTime, DateTime> utc = new(time => time, time => DateTime.SpecifyKind(time, DateTimeKind.Utc));

    /// <summary>Marks the times that are read as UTC, because most databases do not tell.</summary>
    public static void ReadTimesAsUtc<TEntity>(this EntityTypeBuilder<TEntity> builder) where TEntity : class
    {
        foreach (var property in builder.Metadata.GetProperties().Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?)))
            property.SetValueConverter(utc);
    }

    /// <summary>Rows of this table go away with their account.</summary>
    public static void BelongsToAccount<TEntity>(this EntityTypeBuilder<TEntity> builder) where TEntity : class =>
        builder.HasOne<Account>().WithMany().HasForeignKey(nameof(AccountPermission.AccountId)).OnDelete(DeleteBehavior.Cascade);

    /// <summary>
    /// Finds the rows of an account by the index alone, when a search asks for nothing but the account and these columns. Without them, SQL
    /// Server reads a small table as a whole, also with an index on the account. Two people who change their accounts at the same moment
    /// would then wait for the rows of each other, and one of them would get an error. The other engines do not need the columns.
    /// </summary>
    public static void FindByAccount<TEntity>(this EntityTypeBuilder<TEntity> builder, params string[] columns) where TEntity : class =>
        builder.HasIndex(nameof(AccountPermission.AccountId)).HasAnnotation("SqlServer:Include", columns);
}
