using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CommonLibraries.Administration.Database;

/// <summary>What the tables of the administration have in common.</summary>
internal static class AdministrationTables
{
    private static readonly ValueConverter<DateTime, DateTime> utc = new(time => time, time => DateTime.SpecifyKind(time, DateTimeKind.Utc));

    /// <summary>
    /// Names the table, reads its times as UTC, because most databases do not tell, and keeps random rows out of it: a random entry
    /// of the audit would claim something that nobody did.
    /// </summary>
    public static void IsAdministrationTable<TEntity>(this EntityTypeBuilder<TEntity> builder, string name) where TEntity : class
    {
        builder.ToTable(name);
        builder.LeaveOutOfPopulate();
        foreach (var property in builder.Metadata.GetProperties().Where(p => p.ClrType == typeof(DateTime)))
            property.SetValueConverter(utc);
    }
}
