using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries;

/// <summary>Tells the accounts which columns may name one that is gone.</summary>
public static class DeletedAccountExtensions
{
    private const string KeepsAnnotation = "CommonLibraries:KeepsDeletedAccount";

    /// <summary>
    /// Lets this column keep the id of an account that is deleted, as an audit does. Without it, a column whose name ends with
    /// <c>AccountId</c> stops the deletion while it still has the id, because somebody may have forgotten its table.
    /// </summary>
    public static PropertyBuilder<TProperty> KeepsDeletedAccount<TProperty>(this PropertyBuilder<TProperty> builder) =>
        builder.HasAnnotation(KeepsAnnotation, true);

    internal static bool MayKeepDeletedAccount(this IProperty property) => property.FindAnnotation(KeepsAnnotation)?.Value is true;
}
