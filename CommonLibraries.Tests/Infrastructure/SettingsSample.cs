using System.Collections;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;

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

/// <summary>
/// A commented settings file that applications copy from, and the checks that keep it in step with the settings classes.
/// </summary>
internal sealed partial class SettingsSample
{
    private readonly byte[] _file;
    private readonly Dictionary<string, string[]> _comments;

    private SettingsSample(byte[] file) => (_file, _comments) = (file, commentsOf(file));

    /// <summary>What an application reads when it copies the whole file.</summary>
    public IConfigurationRoot Configuration => new ConfigurationBuilder().AddJsonStream(new MemoryStream(_file)).Build();

    /// <summary>The full names of the settings in the file. A list counts as one.</summary>
    public IEnumerable<string> Keys => _comments.Keys.Where(key => !_comments.Keys.Any(other => other.StartsWith($"{key}:", StringComparison.Ordinal)));

    /// <summary>The comment lines above a setting, without the slashes.</summary>
    public string[] CommentsOf(string key) => _comments[key];

    /// <summary>Reads the file of a project, which is next to one of the folders above the calling test.</summary>
    public static SettingsSample Of(string project, [CallerFilePath] string thisFile = "")
    {
        var folder = new DirectoryInfo(Path.GetDirectoryName(thisFile)!);
        while (!Directory.Exists(Path.Combine(folder.FullName, project)))
            folder = folder.Parent ?? throw new DirectoryNotFoundException($"There is no project {project} next to the tests.");
        return new SettingsSample(File.ReadAllBytes(Path.Combine(folder.FullName, project, "appsettings.sample.json")));
    }

    /// <summary>The file has the settings of the classes and no other ones, with their defaults, and explains each.</summary>
    /// <param name="settings">The settings of the classes.</param>
    /// <param name="sections">The sections of the file that the classes describe.</param>
    public void CheckAgainst(IReadOnlyCollection<Setting> settings, params string[] sections) => Assert.Multiple(() =>
    {
        Assert.That(Keys.Where(key => sections.Any(section => key.StartsWith($"{section}:", StringComparison.Ordinal))),
            Is.EquivalentTo(settings.Select(setting => setting.Key)));
        foreach (var setting in settings.Where(setting => _comments.ContainsKey(setting.Key)))
        {
            var value = Configuration.GetSection(setting.Key).Get(setting.Type);
            Assert.That(orNull(value), Is.EqualTo(orNull(setting.Value)), $"the default of {setting.Key}");
            Assert.That(CommentsOf(setting.Key).FirstOrDefault(), Does.StartWith("(Optional) ").Or.StartWith("(Required) "), setting.Key);
            if (setting.Choices != null)
                CheckChoices(setting.Key, setting.Choices, setting.Text);
        }
    });

    /// <summary>The comment above a setting has every possible value on a line of its own, and marks the default.</summary>
    public void CheckChoices(string key, IEnumerable<string> choices, string defaultChoice)
    {
        var lines = CommentsOf(key).SkipWhile(line => !line.EndsWith("Possible values:", StringComparison.Ordinal)).Skip(1)
            .Select(line => choiceLine().Match(line)).TakeWhile(match => match.Success).ToArray();
        Assert.That(lines.Select(match => match.Groups["name"].Value), Is.EquivalentTo(choices), $"the possible values of {key}");
        Assert.That(lines.Where(match => match.Groups["default"].Success).Select(match => match.Groups["name"].Value),
            Is.EqualTo([defaultChoice]), $"the marked default of {key}");
    }

    /// <summary>The settings with other values than in the file, in the form of a configuration.</summary>
    public static IConfigurationRoot Changed(IEnumerable<Setting> settings) => new ConfigurationBuilder()
        .AddInMemoryCollection(settings.SelectMany(setting => setting.Changed is Array list
            ? list.Cast<object>().Select((entry, i) => KeyValuePair.Create($"{setting.Key}:{i}", (string?)$"{entry}"))
            : [KeyValuePair.Create(setting.Key, (string?)$"{setting.Changed}")])).Build();

    // A file cannot leave out a text or a list, so empty means the same.
    private static object? orNull(object? value) => value is "" or ICollection { Count: 0 } ? null : value;

    private static Dictionary<string, string[]> commentsOf(byte[] file)
    {
        var result = new Dictionary<string, string[]>();
        var comments = new List<string>();
        var path = new Stack<string>();
        var reader = new Utf8JsonReader(file, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Allow });
        while (reader.Read())
            switch (reader.TokenType)
            {
                case JsonTokenType.Comment:
                    comments.Add(reader.GetComment().TrimEnd() is { Length: > 0 } line ? line[1..] : "");
                    break;
                case JsonTokenType.PropertyName:
                    path.Push(reader.GetString()!);
                    result.Add(string.Join(':', path.Reverse()), [.. comments]);
                    comments.Clear();
                    break;
                case JsonTokenType.StartObject:
                    break;
                case JsonTokenType.StartArray:
                    while (reader.TokenType != JsonTokenType.EndArray || reader.CurrentDepth != path.Count)
                        reader.Read();
                    path.Pop();
                    break;
                default:
                    path.TryPop(out _);
                    break;
            }
        return result;
    }

    [GeneratedRegex(@"^\s*- (?<name>\w+)(?<default> \(default\))?(:|$)")]
    private static partial Regex choiceLine();
}
