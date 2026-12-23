using System.Reflection;

namespace CommonLibraries;

/// <summary>Extension methods for types and enum values.</summary>
public static class TypeExtensions
{
    /// <summary>True when the type is <paramref name="other"/> or derives from it. <c>int?</c> counts as <c>int</c> on both sides.</summary>
    public static bool IgnoreNullableEqualsOrDerivesFrom(this Type type, Type other) =>
        withoutNullable(other).IsAssignableFrom(withoutNullable(type));

    /// <summary>The attribute on an enum value, or null.</summary>
    public static T? GetAttribute<T>(this Enum value) where T : Attribute =>
        value.GetType().GetField(value.ToString())?.GetCustomAttribute<T>(false);

    /// <summary>The first of the type and its base types that is <paramref name="baseType"/>, or null.</summary>
    /// <param name="type">Where to start.</param>
    /// <param name="baseType">The type to find.</param>
    /// <param name="baseIsGenericType">True when <paramref name="baseType"/> is open, such as <c>typeof(List&lt;&gt;)</c>.</param>
    public static Type? GetBaseType(this Type type, Type baseType, bool baseIsGenericType)
    {
        for (var current = type; current != null; current = current.BaseType)
            if (baseIsGenericType ? current.IsGenericType && current.GetGenericTypeDefinition() == baseType : current == baseType)
                return current;
        return null;
    }

    private static Type withoutNullable(Type type) => Nullable.GetUnderlyingType(type) ?? type;
}
