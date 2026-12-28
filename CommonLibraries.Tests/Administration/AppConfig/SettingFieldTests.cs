using System.Globalization;
using System.Text.Json;
using CommonLibraries.Administration.Services.AppConfig;

namespace CommonLibraries.Tests.Administration.AppConfig;

/// <summary>The forms that a value has in the application, in the database and on the page.</summary>
public class SettingFieldTests
{
    private static SettingField fieldOf(string name) => new(DeliverySettings.Section, typeof(DeliverySettings).GetProperty(name)!);

    [TestCase("PerDay", "7", "7")]
    [TestCase("PerDay", "-7", "-7")]
    [TestCase("Express", "true", "true")]
    [TestCase("Volume", "9000000000000", "9000000000000")]
    [TestCase("Price", "1.50", "1.50")]
    [TestCase("Window", "90061.5", "1.01:01:01.5000000")]
    [TestCase("Window", "0", "00:00:00")]
    [TestCase("Kind", "\"shop\"", "Shop")]
    [TestCase("Carrier", "\" M\\u00fcller \"", " M\u00fcller ")]
    [TestCase("Carrier", "\"\"", "")]
    public void What_the_page_sends_is_stored_as_a_settings_file_has_it(string name, string json, string stored)
    {
        using var _ = new CultureScope("de-DE");
        var field = fieldOf(name);
        var value = field.Read(JsonDocument.Parse(json).RootElement)!;
        Assert.That(SettingField.TextOf(value), Is.EqualTo(stored));
        Assert.That(field.Read(stored), Is.EqualTo(value), "read again");
        Assert.That(JsonSerializer.Serialize(SettingField.JsonOf(value)), Is.EqualTo(json).IgnoreCase, "shown again");
    }

    [TestCase("PerDay", "1.5")]
    [TestCase("PerDay", "\"7\"")]
    [TestCase("PerDay", "99999999999")]
    [TestCase("PerDay", "null")]
    [TestCase("Express", "1")]
    [TestCase("Express", "\"true\"")]
    [TestCase("Price", "true")]
    [TestCase("Price", "1e400")]
    [TestCase("Window", "\"1.00:00:00\"")]
    [TestCase("Window", "1e300")]
    [TestCase("Window", "-900000000000")]
    [TestCase("Kind", "1")]
    [TestCase("Kind", "\"1\"")]
    [TestCase("Kind", "\"Plane\"")]
    [TestCase("Kind", "\"Home, Shop\"")]
    [TestCase("Carrier", "7")]
    [TestCase("Carrier", "null")]
    [TestCase("Carrier", "[]")]
    public void Another_form_is_none(string name, string json) => Assert.That(fieldOf(name).Read(JsonDocument.Parse(json).RootElement), Is.Null);

    [TestCase("PerDay", "7,5")]
    [TestCase("PerDay", "")]
    [TestCase("Express", "yes")]
    [TestCase("Price", "1,5")]
    [TestCase("Window", "soon")]
    [TestCase("Kind", "7")]
    public void A_stored_text_of_another_form_is_none(string name, string text) => Assert.That(fieldOf(name).Read(text), Is.Null);

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _before = CultureInfo.CurrentCulture;

        public CultureScope(string name) => CultureInfo.CurrentCulture = new CultureInfo(name);

        public void Dispose() => CultureInfo.CurrentCulture = _before;
    }
}
