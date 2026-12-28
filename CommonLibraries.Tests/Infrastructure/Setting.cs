namespace CommonLibraries.Tests.Infrastructure;

/// <summary>One setting of a settings class.</summary>
internal sealed record Setting(string Key, Type Type, object? Value)
{
    private Type Kind => Nullable.GetUnderlyingType(Type) ?? Type;

    /// <summary>The names to choose from, or null when the setting is not a choice.</summary>
    public string[]? Choices => Kind == typeof(bool) ? ["true", "false"] : Kind.IsEnum ? Enum.GetNames(Kind) : null;

    /// <summary>The value as a settings file writes it.</summary>
    public string Text => Value is bool isOn ? (isOn ? "true" : "false") : $"{Value}";

    /// <summary>Another value of the same type.</summary>
    public object Changed => Value switch
    {
        bool isOn => !isOn,
        int number => number + 1,
        TimeSpan time => time + TimeSpan.FromHours(1),
        Enum value => Enum.GetValues(Kind).Cast<object>().First(v => !v.Equals(value)),
        _ when Type == typeof(string) => "changed",
        _ when Type == typeof(string[]) => new[] { "http://changed" },
        _ when Type == typeof(int[]) => new[] { 7 },
        _ when Type == typeof(DayOfWeek[]) => new[] { DayOfWeek.Saturday },
        _ when Kind == typeof(TimeSpan) => TimeSpan.FromHours(3),
        _ => throw new NotSupportedException($"{Key} has the type {Type}: say here how to change it.")
    };

    /// <summary>All settings of a settings class and of the classes in it.</summary>
    public static IEnumerable<Setting> AllOf(object settings, string section) => settings.GetType().GetProperties()
        .Where(property => !typeof(Delegate).IsAssignableFrom(property.PropertyType)) // set in code only
        .SelectMany(property =>
        {
            var key = $"{section}:{property.Name}";
            var value = property.GetValue(settings);
            return property.PropertyType.IsClass && property.PropertyType != typeof(string) && !property.PropertyType.IsArray
                ? AllOf(value!, key)
                : [new Setting(key, property.PropertyType, value)];
        });
}
