using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Tests.Accounts.DirectoryLogin;

public class DirectorySettingsFileTests
{
    [Test]
    public void The_settings_block_names_every_setting_with_its_default()
    {
        var file = new ConfigurationBuilder().AddJsonFile(pathOf("CommonLibraries.Accounts/Login/Directory/settings.jsonc")).Build()
            .GetSection("LoginSettings:Directory");
        var defaults = new DirectoryLoginSettings();
        Assert.Multiple(() =>
        {
            foreach (var (name, value) in valuesOf(defaults).Where(v => v.Name != nameof(defaults.Names)))
                Assert.That(file[name] ?? "", Is.EqualTo(value), name);
            Assert.That(file.GetChildren().Select(s => s.Key), Is.EquivalentTo(valuesOf(defaults).Select(v => v.Name)));
            Assert.That(file.GetSection("Names").GetChildren().Select(s => s.Key), Is.EquivalentTo(valuesOf(defaults.Names).Select(v => v.Name)));
        });
    }

    private static IEnumerable<(string Name, string Value)> valuesOf(object settings) =>
        settings.GetType().GetProperties().Select(p => (p.Name, p.GetValue(settings) switch
        {
            null or Dictionary<string, string[]> { Count: 0 } => "",
            bool value => value ? "True" : "False",
            var value => value.ToString()!
        }));

    private static string pathOf(string file)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "CommonLibraries.slnx")))
            folder = folder.Parent;
        return Path.Combine(folder.FullName, file);
    }
}
