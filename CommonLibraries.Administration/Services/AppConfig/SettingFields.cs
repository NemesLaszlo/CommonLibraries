using System.Linq.Expressions;
using System.Reflection;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Administration.Services.AppConfig.LogLevels;
using CommonLibraries.Administration.Services.AppConfig.Logo;
using CommonLibraries.AspNetCore.Filters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>All settings that administrators change: those of the library and those that the application added.</summary>
internal sealed class SettingFields(IServiceCollection services, IConfiguration configuration)
{
    // They hold credentials, or are read before the saved settings are there, or decide who gets in. What the page may change in them,
    // the library offers itself.
    private static readonly string[] reserved =
        ["Administration", "CacheSettings", "ConfigSync", "ConnectionStrings", "DatabaseSettings", "HttpSettings", "LoginSettings", "SecurityHeaders", "Serilog"];

    private static readonly Type[] types = [typeof(bool), typeof(int), typeof(long), typeof(decimal), typeof(string), typeof(TimeSpan)];

    private readonly List<SettingGroup> _groups = [];

    public IReadOnlyList<SettingGroup> Groups => _groups;

    /// <summary>True when the application has a store for the logo.</summary>
    public bool HasLogo { get; set; }

    /// <summary>Adds settings of the application.</summary>
    /// <exception cref="ArgumentException">They cannot be on the page; the message says why.</exception>
    public void AddOfApplication<TSettings>(string section, Expression<Func<TSettings, object?>>[] fields) where TSettings : class, new()
    {
        if (string.IsNullOrWhiteSpace(section))
            throw new ArgumentException($"The settings of {typeof(TSettings).Name} need the name of their section.");
        if (reserved.FirstOrDefault(r => isInside(section, r)) is { } taken)
            throw new ArgumentException($"The section '{section}' cannot be on the app configuration page, because {taken} belongs to the libraries. " +
                "Use a section of your own.");
        if (fields.Length == 0)
            throw new ArgumentException($"Name the settings of {typeof(TSettings).Name} that administrators change.");
        Add(section, fields);
    }

    /// <summary>Binds a settings class to its section and puts the named properties on the page.</summary>
    /// <exception cref="ArgumentException">A property cannot be on the page; the message says why.</exception>
    public void Add<TSettings>(string section, params Expression<Func<TSettings, object?>>[] fields) where TSettings : class, new()
    {
        if (_groups.Any(g => g.Type == typeof(TSettings)))
            throw new ArgumentException($"The settings of {typeof(TSettings).Name} were added twice. Name all of them in one call.");
        var added = new List<SettingField>();
        foreach (var property in fields.Select(propertyOf))
        {
            var field = new SettingField(section, property);
            check(field);
            if (_groups.SelectMany(g => g.Fields).Concat(added).Any(f => f.Name.Equals(field.Name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"The setting {field.Name} was added twice.");
            added.Add(field);
        }
        var group = new SettingGroup(section, typeof(TSettings), added);
        _groups.Add(group);
        services.AddChecked<TSettings>(configuration, group);
    }

    /// <summary>Puts on the page whether visitors can make an account. The accounts bind the class themselves.</summary>
    public void AddRegistration() => _groups.Add(new SettingGroup(LocalLoginSettings.Section, typeof(LocalLoginSettings),
        [new SettingField(LocalLoginSettings.Section, typeof(LocalLoginSettings).GetProperty(nameof(LocalLoginSettings.AllowRegistration))!)]));

    /// <summary>Puts the levels of the log on the page. The logger reads them itself, so there is nothing to bind.</summary>
    public void AddLogLevels() => _groups.Add(new LogLevelGroup());

    /// <summary>
    /// Takes the key of the logo out of the saved texts, because it is no setting. Null when there is none. Without a store for the logo
    /// it stays there as an unknown setting.
    /// </summary>
    public string? TakeLogo(Dictionary<string, string> stored)
    {
        if (!HasLogo || !stored.Remove(StoredSetting.Logo, out var key))
            return null;
        return LogoType.OfKey(key) == null ? null : key;
    }

    /// <summary>The group that has the setting with this full name, or null.</summary>
    public SettingGroup? GroupOf(string name) => _groups.Find(g => g.Find(name) != null);

    /// <summary>Stops the start when a value of the file or the environment breaks a rule.</summary>
    /// <exception cref="OptionsValidationException">The message has a sentence for each value.</exception>
    public void CheckDefaults()
    {
        var problems = _groups.SelectMany(g => g.ProblemsOf(g.Read(configuration))).Select(p => p.ToString()).ToArray();
        if (problems.Length > 0)
            throw new OptionsValidationException(Options.DefaultName, typeof(SettingFields), problems);
    }

    private static bool isInside(string section, string other) => section.Equals(other, StringComparison.OrdinalIgnoreCase) ||
        section.StartsWith($"{other}:", StringComparison.OrdinalIgnoreCase);

    private static PropertyInfo propertyOf<TSettings>(Expression<Func<TSettings, object?>> field)
    {
        // A number or a truth value becomes an object first.
        var body = field.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : field.Body;
        return body is MemberExpression { Member: PropertyInfo property, Expression: ParameterExpression }
            ? property
            : throw new ArgumentException($"'{field.Body}' is not a setting of {typeof(TSettings).Name}. Name a property of the class itself, " +
                "such as s => s.Enabled. A setting of a nested object needs a class and a section of its own.");
    }

    private static void check(SettingField field)
    {
        var type = field.Property.PropertyType;
        if (!type.IsEnum && !types.Contains(type))
            throw new ArgumentException($"The setting {field.Name} cannot be on the app configuration page, because it is a {type.Name}. Possible are bool, " +
                "int, long, decimal, string, TimeSpan and an enum. For a choice of several things, use one bool for each.");
        if (field.Property.SetMethod is not { IsPublic: true })
            throw new ArgumentException($"The setting {field.Name} cannot be on the app configuration page, because its property cannot be set.");
        if (CredentialNameRules.IsCredential(field.Name[(field.Name.LastIndexOf(':') + 1)..]))
            throw new ArgumentException($"The setting {field.Name} cannot be on the app configuration page, because its name is that of a credential, and " +
                "everybody who opens the page would see it. Keep it in an environment variable. If it is none, give it another name.");
        if (field.Name.Length > StoredSetting.NameLength)
            throw new ArgumentException($"The setting {field.Name} cannot be on the app configuration page, because its full name is longer than " +
                $"{StoredSetting.NameLength} characters.");
    }
}
