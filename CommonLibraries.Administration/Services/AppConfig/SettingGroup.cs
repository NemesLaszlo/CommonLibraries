using System.ComponentModel.DataAnnotations;
using CommonLibraries.Administration.Models.AppConfig;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>
/// The settings class of a section, with those of its settings that administrators change. The rules are the attributes of the class,
/// so a value from a file and one from the app configuration page are checked alike.
/// </summary>
internal class SettingGroup(string section, Type type, IReadOnlyList<SettingField> fields)
{
    public string Section { get; } = section;

    public Type Type { get; } = type;

    public IReadOnlyList<SettingField> Fields { get; } = fields;

    /// <summary>The settings as a configuration has them.</summary>
    /// <exception cref="InvalidOperationException">A value has the wrong form, such as a text for a number.</exception>
    public virtual object Read(IConfiguration configuration) => configuration.GetSection(Section).Get(Type) ?? Activator.CreateInstance(Type)!;

    /// <summary>The setting with this full name, or null.</summary>
    public SettingField? Find(string name) => Fields.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>What is wrong with a value for itself, without a look at the other settings. Null when all is well.</summary>
    /// <param name="field">The setting.</param>
    /// <param name="value">The value, or null when it did not have the form of one.</param>
    public string? ProblemOf(SettingField field, object? value)
    {
        if (value == null)
            return field.Expected;
        if (value is string { Length: > StoredSetting.ValueLength })
            return $"The text is longer than {StoredSetting.ValueLength} characters.";

        // Some rules look at the object that the value belongs to.
        var settings = Activator.CreateInstance(Type)!;
        field.Property.SetValue(settings, value);
        var results = new List<ValidationResult>();
        Validator.TryValidateProperty(value, new ValidationContext(settings) { MemberName = field.Property.Name }, results);

        return results.Count == 0 ? problemOf(value) : results[0].ErrorMessage ?? "The value is not valid.";
    }

    /// <summary>What is wrong with the settings; empty when all is well.</summary>
    public IReadOnlyList<SettingProblem> ProblemsOf(object settings)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(settings, new ValidationContext(settings), results, validateAllProperties: true);
        return
        [
            .. results.SelectMany(result => result.MemberNames.DefaultIfEmpty(null)
                .Select(member => new SettingProblem(nameOf(member), result.ErrorMessage ?? "The value is not valid."))),
            .. Fields.Select(field => (field, Problem: problemOf(field.Property.GetValue(settings)))).Where(f => f.Problem != null)
                .Select(f => new SettingProblem(f.field.Name, f.Problem!))
        ];
    }

    private string nameOf(string? member) =>
        member == null ? Section : Fields.FirstOrDefault(f => f.Property.Name == member)?.Name ?? $"{Section}:{member}";

    private static string? problemOf(object? value) => value switch
    {
        // It would end the line of a log or a mail and begin another one.
        string text when text.Any(char.IsControl) => "The text has a line break or another character that is not visible.",
        // The configuration takes any number for an enum.
        Enum choice when !Enum.IsDefined(choice.GetType(), choice) => $"Possible values: {string.Join(", ", Enum.GetNames(choice.GetType()))}.",
        _ => null
    };
}
