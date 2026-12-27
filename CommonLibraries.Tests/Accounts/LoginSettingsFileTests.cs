using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Tests.Accounts;

/// <summary>Applications copy docs/login-settings.jsonc, so it has to say what the code does.</summary>
public class LoginSettingsFileTests
{
    // The settings of the company directory are not in the file yet.
    private static readonly string[] missing = ["Directory", "DirectoryRecheckInterval", "DirectoryOfflineLimit"];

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
        .Select(l => l.Split(':')[1].Trim(' ', ',')), Has.Exactly(4).Items.And.All.EqualTo("\"\""));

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
        var section = JsonSerializer.SerializeToNode(login)!.AsObject();
        section["CleanUp"] = JsonSerializer.SerializeToNode(cleanUp);
        foreach (var name in missing)
            section.Remove(name);
        return new JsonObject { ["HttpSettings"] = JsonSerializer.SerializeToNode(http), ["LoginSettings"] = section };
    }

    private static JsonObject read() => JsonNode.Parse(File.ReadAllText(pathOf()), documentOptions: new JsonDocumentOptions
    {
        CommentHandling = JsonCommentHandling.Skip
    })!.AsObject();

    private static JsonObject changedOf(JsonObject json) => new(json.Select(setting => new KeyValuePair<string, JsonNode?>(setting.Key, setting.Value switch
    {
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
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(test)!, "..", "..", "docs", "login-settings.jsonc"));
}
