using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Tests.Accounts.Settings;

/// <summary>Applications copy from the settings sample of the accounts, so it has to say what the code does.</summary>
public class SettingsSampleTests
{
    private static readonly JsonSerializerOptions withNames = new() { Converters = { new JsonStringEnumConverter() } };

    /// <summary>The settings that accept one of several names.</summary>
    private static readonly Dictionary<string, Type> choices = new()
    {
        ["Type"] = typeof(DirectoryType),
        ["Encryption"] = typeof(DirectoryEncryption)
    };

    [Test]
    public void The_file_has_every_setting_and_no_other() =>
        Assert.That(namesIn(read()).Order(), Is.EqualTo(namesIn(toJson(new HttpSettings(), new LoginSettings(), new CleanUpSettings())).Order()));

    [Test]
    public void The_file_has_the_defaults() =>
        Assert.That(textOf(bound(read())), Is.EqualTo(textOf(toJson(new HttpSettings(), new LoginSettings(), new CleanUpSettings()))));

    [Test]
    public void Every_setting_of_the_file_is_read()
    {
        var file = read();
        // Its values are days and months, which not every text is.
        file["LoginSettings"]!.AsObject().Remove("CleanUp");
        var changed = changedOf(file);
        var result = bound(changed);
        result["LoginSettings"]!.AsObject().Remove("CleanUp");
        Assert.That(textOf(result), Is.EqualTo(textOf(changed)));
    }

    [Test]
    public void Secrets_ship_empty() => Assert.That(File.ReadAllLines(pathOf()).Where(l => l.Contains("Secret\":") || l.Contains("Password\":"))
        .Select(l => l.Split(':')[1].Trim(' ', ',')), Has.Exactly(5).Items.And.All.EqualTo("\"\""));

    [Test]
    public void Every_choice_lists_all_names_and_marks_the_default()
    {
        var lines = File.ReadAllLines(pathOf()).Select(l => l.Trim()).ToArray();
        foreach (var (setting, type) in choices)
        {
            var at = Array.FindIndex(lines, l => l.StartsWith($"\"{setting}\":", StringComparison.Ordinal));
            var comment = lines[..at].Reverse().TakeWhile(l => l.StartsWith("//", StringComparison.Ordinal)).ToArray();
            foreach (var name in Enum.GetNames(type))
                Assert.That(comment, Has.One.StartsWith($"// - {name}{(lines[at].Contains($"\"{name}\"") ? " (default)" : "")}:"), $"{setting} {name}");
        }
    }

    [Test]
    public void Nothing_copies_the_sample_into_an_application() =>
        Assert.That(File.Exists(Path.Combine(AppContext.BaseDirectory, "appsettings.sample.json")), Is.False);

    /// <summary>What an application has after reading these settings.</summary>
    private static JsonObject bound(JsonObject settings)
    {
        using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(settings));
        var configuration = new ConfigurationBuilder().AddJsonStream(stream).Build();
        return toJson(configuration.GetSection(HttpSettings.Section).Get<HttpSettings>()!, configuration.GetSection(LoginSettings.Section).Get<LoginSettings>()!,
            configuration.GetSection(CleanUpSettings.Section).Get<CleanUpSettings>() ?? new CleanUpSettings());
    }

    private static JsonObject toJson(HttpSettings http, LoginSettings login, CleanUpSettings cleanUp)
    {
        var section = JsonSerializer.SerializeToNode(login, withNames)!.AsObject();
        section["CleanUp"] = JsonSerializer.SerializeToNode(cleanUp);
        return new JsonObject { ["HttpSettings"] = JsonSerializer.SerializeToNode(http), ["LoginSettings"] = section };
    }

    private static JsonObject read() => JsonNode.Parse(File.ReadAllText(pathOf()), documentOptions: new JsonDocumentOptions
    {
        CommentHandling = JsonCommentHandling.Skip
    })!.AsObject();

    private static JsonObject changedOf(JsonObject json) => new(json.Select(setting => new KeyValuePair<string, JsonNode?>(setting.Key, setting.Value switch
    {
        // Only the port has no value of its own.
        null => 1,
        _ when choices.TryGetValue(setting.Key, out var type) => Enum.GetNames(type).Last(),
        JsonObject { Count: 0 } => new JsonObject { ["Changed"] = new JsonArray("changed") },
        JsonObject section => changedOf(section),
        JsonArray => new JsonArray("changed"),
        JsonValue value when value.TryGetValue<bool>(out var isOn) => !isOn,
        JsonValue value when value.TryGetValue<int>(out var number) => number + 1,
        _ => TimeSpan.TryParse(setting.Value!.GetValue<string>(), out _) ? (JsonNode)"02:03:04" : "changed"
    })));

    private static IEnumerable<string> namesIn(JsonObject json, string prefix = "") => json.SelectMany(setting =>
        setting.Value is JsonObject section ? namesIn(section, $"{prefix}{setting.Key}:") : [prefix + setting.Key]);

    // By name, because the order does not matter. A file cannot say null for a text or a list, so empty means the same.
    private static string textOf(JsonObject json, string prefix = "") => string.Join('\n', json.OrderBy(s => s.Key, StringComparer.Ordinal).Select(setting =>
        setting.Value is JsonObject section
            ? textOf(section, $"{prefix}{setting.Key}:")
            : $"{prefix}{setting.Key}={(setting.Value?.ToJsonString() ?? "null").Replace("\"\"", "null").Replace("[]", "null")}"));

    private static string pathOf([CallerFilePath] string test = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(test)!, "..", "..", "..", "CommonLibraries.Accounts", "appsettings.sample.json"));
}
