using System.Reflection;

namespace CommonLibraries;

/// <summary>
/// Copies properties between models and DTOs. A property is copied when both sides have one with the same name and exactly
/// the same type; everything else is left as it is. References are copied, not cloned.
/// </summary>
public static class DomainClassExtensions
{
    /// <summary>Creates a <typeparamref name="TOut"/> with the matching properties of this object.</summary>
    public static TOut Convert<TOut>(this IDomainClass? source) where TOut : IDomainClass, new() => source.UnsafeConvert<TOut>();

    /// <inheritdoc cref="Convert{TOut}" />
    public static TOut UnsafeConvert<TOut>(this IDomainClass? source) where TOut : new()
    {
        var target = new TOut();
        CopyProperties(source, target);
        return target;
    }

    /// <summary>Copies the matching properties to an object that is not a domain class.</summary>
    public static void UnsafeCopyTo(this IDomainClass? source, object target) => CopyProperties(source, target);

    /// <summary>Copies the matching properties from an object that is not a domain class.</summary>
    public static void UnsafeCopyFrom(this IDomainClass? target, object source) => CopyProperties(source, target);

    /// <summary>Copies the matching properties of <paramref name="source"/> to this object.</summary>
    public static void CopyPropertiesFrom(this IDomainClass target, IDomainClass source, params string[] ignoreProperties) =>
        CopyProperties(source, target, ignoreProperties);

    /// <summary>Copies the matching properties of this object to <paramref name="target"/>.</summary>
    public static void CopyPropertiesTo(this IDomainClass source, IDomainClass target, params string[] ignoreProperties) =>
        CopyProperties(source, target, ignoreProperties);

    /// <summary>Copies the matching properties of any two objects. Does nothing when one of them is null.</summary>
    public static void CopyProperties(object? source, object? target, params string[] ignoreProperties)
    {
        if (source == null || target == null)
            return;
        var targets = target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0)
            .ToLookup(p => p.Name);
        foreach (var from in source.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (from.GetMethod is not { IsPublic: true } || from.GetIndexParameters().Length > 0 || ignoreProperties.Contains(from.Name))
                continue;
            targets[from.Name].FirstOrDefault(p => p.PropertyType == from.PropertyType)?.SetValue(target, from.GetValue(source));
        }
    }
}
