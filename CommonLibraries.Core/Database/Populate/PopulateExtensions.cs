using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries;

/// <summary>Tells the generator of random data which tables are not for it.</summary>
public static class PopulateExtensions
{
    private const string LeftOutAnnotation = "CommonLibraries:LeaveOutOfPopulate";

    /// <summary>
    /// Keeps random rows out of this table, for example because a random row would be a key that nobody made. No table that is
    /// filled may need a row of it. The other <c>database</c> commands treat the table like any other.
    /// </summary>
    public static EntityTypeBuilder<TEntity> LeaveOutOfPopulate<TEntity>(this EntityTypeBuilder<TEntity> builder) where TEntity : class =>
        builder.HasAnnotation(LeftOutAnnotation, true);

    internal static bool IsLeftOutOfPopulate(this IEntityType entity) =>
        entity.GetAllBaseTypesInclusive().Any(e => e.FindAnnotation(LeftOutAnnotation)?.Value is true);
}
