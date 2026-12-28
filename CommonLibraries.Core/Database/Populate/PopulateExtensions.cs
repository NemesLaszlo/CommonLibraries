using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries;

/// <summary>Tells the generator of random data which tables are not for it, and what a row of the others needs.</summary>
public static class PopulateExtensions
{
    private const string LeftOutAnnotation = "CommonLibraries:LeaveOutOfPopulate";

    // Not an annotation: the snapshot of a migration has all annotations of the model, and cannot have code.
    private static readonly ConcurrentDictionary<Type, Action<object>> corrections = [];

    /// <summary>
    /// Keeps random rows out of this table, for example because a random row would be a key that nobody made. No table that is
    /// filled may need a row of it. The other <c>database</c> commands treat the table like any other.
    /// </summary>
    public static EntityTypeBuilder<TEntity> LeaveOutOfPopulate<TEntity>(this EntityTypeBuilder<TEntity> builder) where TEntity : class =>
        builder.HasAnnotation(LeftOutAnnotation, true);

    /// <summary>
    /// Changes each random row of this table before it is saved. For columns that a check constraint compares or limits, because random
    /// values know nothing of it. Keys, references and unique columns have their final values already and have to stay as they are.
    /// </summary>
    /// <example><code>builder.CorrectInPopulate(order => order.Total = order.Subtotal + order.DeliveryPrice);</code></example>
    public static EntityTypeBuilder<TEntity> CorrectInPopulate<TEntity>(this EntityTypeBuilder<TEntity> builder, Action<TEntity> correct)
        where TEntity : class
    {
        corrections[typeof(TEntity)] = row => correct((TEntity)row);
        return builder;
    }

    internal static void CorrectInPopulate(this IEntityType entity, object row)
    {
        foreach (var type in entity.GetAllBaseTypesInclusive())
            if (corrections.TryGetValue(type.ClrType, out var correct))
                correct(row);
    }

    internal static bool IsLeftOutOfPopulate(this IEntityType entity) =>
        entity.GetAllBaseTypesInclusive().Any(e => e.FindAnnotation(LeftOutAnnotation)?.Value is true);
}
