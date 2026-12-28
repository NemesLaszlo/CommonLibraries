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
}
