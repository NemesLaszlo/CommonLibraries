using System.Runtime.CompilerServices;
using CommonLibraries.Accounts.Services.Login.OAuth;
using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>Applications copy settings.jsonc, so it has to say what the code does.</summary>
public class ProviderSettingsFileTests
{
    [Test]
    public void The_settings_block_names_every_setting_with_its_default()
    {
        var file = new ConfigurationBuilder().AddJsonFile(pathOf()).Build().GetSection("LoginSettings:OAuthSettings");
        var settings = file.AsEnumerable(makePathsRelative: true).Where(s => !file.GetSection(s.Key).GetChildren().Any());
        Assert.That(settings.Select(s => $"{s.Key}={s.Value}"), Is.EquivalentTo(valuesOf(new OAuthLoginSettings())));
    }

    [Test]
    public void The_settings_block_has_the_address_to_come_back_to()
    {
        var on = new ProviderLoginSettings { Enabled = true };
        var providers = new LoginProviders(Options.Create(new LoginSettings
        {
            OAuthSettings = new OAuthLoginSettings
            {
                Microsoft = new MicrosoftLoginSettings { Enabled = true, TenantId = "common" },
                Google = on,
                Okta = new OktaLoginSettings { Enabled = true }
            }
        }));
        var lines = File.ReadAllLines(pathOf()).Select(l => l.Trim(' ', '/')).ToArray();
        Assert.That(providers.Enabled.Select(p => "https://app.example.com" + p.CallbackPath), Has.Exactly(3).Items.And.All.Matches<string>(lines.Contains));
    }

    private static IEnumerable<string> valuesOf(object settings, string prefix = "") => settings.GetType().GetProperties().SelectMany(p =>
        p.GetValue(settings) switch
        {
            ProviderLoginSettings provider => valuesOf(provider, $"{prefix}{p.Name}:"),
            var value => [$"{prefix}{p.Name}={value}"]
        });

    private static string pathOf([CallerFilePath] string test = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(test)!,
        "..", "..", "..", "..", "CommonLibraries.Accounts", "Services", "Login", "OAuth", "settings.jsonc"));
}
