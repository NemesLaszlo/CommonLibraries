using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>
/// A setting that administrators change on the app configuration page. Its value has three forms: that of its property, the text of a settings
/// file, which is also stored, and the JSON of the page.
/// </summary>
internal sealed class SettingField(string section, PropertyInfo property)
{
    private readonly RangeAttribute? _range = property.GetCustomAttribute<RangeAttribute>(inherit: true);

    public PropertyInfo Property { get; } = property;

    /// <summary>The full name, as in a settings file, such as <c>Administration:App:Name</c>.</summary>
    public string Name { get; } = $"{section}:{property.GetCustomAttribute<ConfigurationKeyNameAttribute>()?.Name ?? property.Name}";

    /// <summary>True when the audit must not say what the value was and is.</summary>
    public bool WithoutValues { get; } = property.IsDefined(typeof(AuditWithoutValuesAttribute), inherit: true);

    public SettingValueType Type { get; } = typeOf(property.PropertyType);

    /// <summary>The smallest value, or null.</summary>
    public object? Smallest => limitOf(_range?.Minimum);

    /// <summary>The largest value, or null.</summary>
    public object? Largest => limitOf(_range?.Maximum);

    /// <summary>The most characters of a text; null for everything else.</summary>
    public int? MaxLength { get; } = property.PropertyType != typeof(string) ? null
        : Math.Min(StoredSetting.ValueLength, property.GetCustomAttribute<MaxLengthAttribute>(inherit: true)?.Length
            ?? property.GetCustomAttribute<StringLengthAttribute>(inherit: true)?.MaximumLength ?? StoredSetting.ValueLength);

    /// <summary>True for a text that may not be empty.</summary>
    public bool IsRequired { get; } = property.PropertyType == typeof(string) && property.IsDefined(typeof(RequiredAttribute), inherit: true);

    /// <summary>The names to choose from; null when it is not a choice.</summary>
    public string[]? Choices { get; } = property.PropertyType.IsEnum ? Enum.GetNames(property.PropertyType) : null;

    /// <summary>What a value has to be, as a sentence for people.</summary>
    public string Expected => Type switch
    {
        SettingValueType.YesNo => "This is true or false.",
        SettingValueType.Number => "This needs a whole number.",
        SettingValueType.Decimal => "This needs a number.",
        SettingValueType.Duration => "This needs a duration.",
        SettingValueType.Choice => $"Possible values: {string.Join(", ", Choices!)}.",
        _ => "This needs a text."
    };

    /// <summary>The value as a settings file has it.</summary>
    public static string TextOf(object value) => value switch
    {
        bool yes => yes ? "true" : "false",
        TimeSpan time => time.ToString("c", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!
    };

    /// <summary>The value for the page. A duration is a number of seconds, which every page can show in its own way.</summary>
    public static object? JsonOf(object? value) => value switch
    {
        TimeSpan time => time.TotalSeconds,
        Enum choice => choice.ToString(),
        _ => value
    };

    /// <summary>Reads a stored text. Null when it has the wrong form.</summary>
    public object? Read(string text)
    {
        var type = Property.PropertyType;
        if (type.IsEnum)
            return Choices!.FirstOrDefault(c => c.Equals(text, StringComparison.OrdinalIgnoreCase)) is { } choice ? Enum.Parse(type, choice) : null;
        if (type == typeof(bool))
            return bool.TryParse(text, out var yes) ? yes : null;
        if (type == typeof(int))
            return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;
        if (type == typeof(long))
            return long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;
        if (type == typeof(decimal))
            return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                ? number : null;
        if (type == typeof(TimeSpan))
            return TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var time) ? time : null;
        return text;
    }

    /// <summary>Reads what the page sent. Null when it has the wrong form.</summary>
    public object? Read(JsonElement json) => (Type, json.ValueKind) switch
    {
        (SettingValueType.YesNo, JsonValueKind.True or JsonValueKind.False) => json.GetBoolean(),
        (SettingValueType.Number or SettingValueType.Decimal, JsonValueKind.Number) => Read(json.GetRawText()),
        // A TimeSpan cannot hold many more seconds than this.
        (SettingValueType.Duration, JsonValueKind.Number) => json.TryGetDecimal(out var seconds) && Math.Abs(seconds) < 900_000_000_000
            ? TimeSpan.FromTicks((long)(seconds * TimeSpan.TicksPerSecond)) : null,
        (SettingValueType.Text or SettingValueType.Choice, JsonValueKind.String) => Read(json.GetString()!),
        _ => null
    };

    private static SettingValueType typeOf(Type type) => type switch
    {
        { IsEnum: true } => SettingValueType.Choice,
        _ when type == typeof(bool) => SettingValueType.YesNo,
        _ when type == typeof(int) || type == typeof(long) => SettingValueType.Number,
        _ when type == typeof(decimal) => SettingValueType.Decimal,
        _ when type == typeof(TimeSpan) => SettingValueType.Duration,
        _ => SettingValueType.Text
    };

    // The attribute has a text for the limits of some types.
    private object? limitOf(object? limit) => limit == null ? null : Read(TextOf(limit));
}
