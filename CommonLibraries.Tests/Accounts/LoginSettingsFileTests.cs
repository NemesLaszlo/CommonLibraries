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
    public void The_file_has_every_setting_and_no_other() => Assert.That(namesIn(read()).Order(), Is.EqualTo(namesIn(defaults()).Order()));

    [Test]
    public void The_file_has_the_defaults()
    {
        var section = new ConfigurationBuilder().AddJsonFile(pathOf()).Build().GetSection("LoginSettings");
        var settings = section.Get<LoginSettings>()!;
        Assert.That(settings.HubPaths, Is.EqualTo(["/hubs"]), "what the code takes for null");
        settings.HubPaths = null;
        Assert.That(textOf(toJson(settings, section.GetSection("CleanUp").Get<CleanUpSettings>()!)), Is.EqualTo(textOf(defaults())));
    }

    [Test]
    public void Secrets_ship_empty() => Assert.That(File.ReadAllLines(pathOf()).Where(l => l.Contains("Secret\":") || l.Contains("Password\":"))
        .Select(l => l.Split(':')[1].Trim(' ', ',')), Has.Exactly(4).Items.And.All.EqualTo("\"\""));

    private static JsonObject defaults() => toJson(new LoginSettings(), new CleanUpSettings());

    private static JsonObject toJson(LoginSettings settings, CleanUpSettings cleanUp)
    {
        var json = JsonSerializer.SerializeToNode(settings)!.AsObject();
        json["CleanUp"] = JsonSerializer.SerializeToNode(cleanUp);
        foreach (var name in missing)
            json.Remove(name);
        return json;
    }

    private static JsonObject read() => JsonNode.Parse(File.ReadAllText(pathOf()), documentOptions: new JsonDocumentOptions
    {
        CommentHandling = JsonCommentHandling.Skip
    })!["LoginSettings"]!.AsObject();

    private static IEnumerable<string> namesIn(JsonObject json, string prefix = "") => json.SelectMany(setting =>
        setting.Value is JsonObject section ? namesIn(section, $"{prefix}{setting.Key}:") : [prefix + setting.Key]);

    // A file cannot say null for a text or a list, so empty means the same.
    private static string textOf(JsonObject json) => json.ToJsonString().Replace("\"\"", "null").Replace("[]", "null");

    private static string pathOf([CallerFilePath] string test = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(test)!, "..", "..", "docs", "login-settings.jsonc"));
}
