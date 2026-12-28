using System.ComponentModel;
using System.Reflection;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Core.Settings;

/// <summary>Compares the texts of a section with the types of the class that it is read into.</summary>
internal static class SettingForms
{
    private const BindingFlags PublicProperty = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;

    /// <returns>One sentence for each value that cannot be read. Settings that the class does not have are fine.</returns>
    public static IEnumerable<string> FindMistakes(IConfigurationSection section, Type type)
    {
        if (!string.IsNullOrEmpty(section.Value))
            yield return $"{section.Path} is a group of settings, not a single value.";

        foreach (var child in section.GetChildren())
        {
            var property = type.GetProperty(child.Key, PublicProperty);
            if (property == null)
                continue;

            var mayBeNull = new NullabilityInfoContext().Create(property).WriteState != NullabilityState.NotNull;
            foreach (var mistake in findMistakesIn(child, property.PropertyType, mayBeNull))
                yield return mistake;
        }
    }

    private static IEnumerable<string> findMistakesIn(IConfigurationSection setting, Type type, bool mayBeNull)
    {
        // .NET reads bytes from one text, and complains itself.
        if (type == typeof(byte[]))
            return [];
        if (elementTypeOf(type) is { } elementType)
            return findMistakesInList(setting, elementType);
        // Also a type such as Uri or TimeSpan, which .NET makes from a text.
        if (TypeDescriptor.GetConverter(type).CanConvertFrom(typeof(string)))
            return findMistakesInText(setting, type, mayBeNull);
        return FindMistakes(setting, type);
    }

    private static IEnumerable<string> findMistakesInList(IConfigurationSection list, Type elementType)
    {
        if (!string.IsNullOrEmpty(list.Value))
            yield return $"{list.Path} is a list, so its first value belongs to {list.Path}:0, "
                + $"or {list.Path.Replace(":", "__", StringComparison.Ordinal)}__0 as an environment variable.";

        foreach (var mistake in list.GetChildren().SelectMany(entry => findMistakesIn(entry, elementType, mayBeNull: true)))
            yield return mistake;
    }

    private static IEnumerable<string> findMistakesInText(IConfigurationSection setting, Type type, bool mayBeNull)
    {
        // Since .NET 10, a null in the file replaces the default. The code that reads such a property does not expect it.
        if (setting.Value == null)
            return mayBeNull ? [] : [$"{setting.Path} is null. Write a value, or leave the setting out."];

        return hasForm(setting.Value, type) ? [] : [$"{setting.Path} has to be {describe(type)}."];
    }

    private static Type? elementTypeOf(Type type)
    {
        if (type.IsArray)
            return type.GetElementType();
        var isList = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);
        return isList ? type.GetGenericArguments()[0] : null;
    }

    private static bool hasForm(string text, Type type)
    {
        var form = Nullable.GetUnderlyingType(type) ?? type;
        // The converter would take a number too.
        if (form.IsEnum && text.Length > 0)
            return Enum.GetNames(form).Contains(text, StringComparer.OrdinalIgnoreCase);
        try
        {
            TypeDescriptor.GetConverter(type).ConvertFromInvariantString(text);
            return true;
        }
        catch (Exception) // each converter has its own
        {
            return false;
        }
    }

    private static string describe(Type type)
    {
        var form = Nullable.GetUnderlyingType(type) ?? type;
        if (form.IsEnum)
            return $"one of {string.Join(", ", Enum.GetNames(form))}";
        if (form == typeof(bool))
            return "true or false";
        if (form == typeof(int) || form == typeof(long))
            return "a whole number";
        if (form == typeof(TimeSpan))
            return "a length of time, such as 12:00:00 or 365.00:00:00";
        if (form == typeof(decimal) || form == typeof(double))
            return "a number";
        return $"a {form.Name}";
    }
}
