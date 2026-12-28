using System.Reflection;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Administration.Services.Settings;

/// <summary>A setting that administrators change on the settings page.</summary>
internal sealed class SettingField(string section, PropertyInfo property)
{
    public PropertyInfo Property { get; } = property;

    /// <summary>The full name, as in a settings file, such as <c>Administration:App:Name</c>.</summary>
    public string Name { get; } = $"{section}:{property.GetCustomAttribute<ConfigurationKeyNameAttribute>()?.Name ?? property.Name}";

    /// <summary>True when the audit must not say what the value was and is.</summary>
    public bool WithoutValues { get; } = property.IsDefined(typeof(AuditWithoutValuesAttribute), inherit: true);
}
