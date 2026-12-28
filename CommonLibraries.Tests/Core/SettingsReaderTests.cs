using System.Text;
using CommonLibraries.Core.Settings;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Tests.Core;

public class SettingsReaderTests
{
    private enum Store
    {
        Folder,
        S3
    }

    private sealed class ShopSettings
    {
        public string Name { get; set; } = "Shop";

        public string? Password { get; set; }

        public int Limit { get; set; } = 5;

        public int? OptionalLimit { get; set; }

        public decimal Price { get; set; }

        public bool Enabled { get; set; }

        public Store Store { get; set; }

        public TimeSpan KeepFor { get; set; }

        public Uri? Address { get; set; }

        public string[] Urls { get; set; } = [];

        public int[] Sizes { get; set; } = [];

        public List<DayOfWeek> Days { get; set; } = [];

        public byte[] Key { get; set; } = [];

        public Server Mail { get; set; } = new();

        public Server[] Servers { get; set; } = [];
    }

    private sealed class Server
    {
        public string Host { get; set; } = "";

        public int Port { get; set; } = 25;
    }

    [Test]
    public void Correct_settings_are_read()
    {
        var settings = read("""
            {
              "name": "Bikes", "Password": null, "Limit": 7, "OptionalLimit": "", "Price": 1.5, "Enabled": true, "Store": "s3",
              "KeepFor": "1.00:00:00", "Address": "https://example.com", "Urls": [ "a", "b" ], "Sizes": [], "Days": [ "monday" ], "Key": "AQI=",
              "Mail": { "Host": "mail" }, "Servers": [ { "Host": "one", "Port": 1 } ], "Unknown": { "Is": "fine" }
            }
            """);
        var shop = settings.ReadSection<ShopSettings>("Shop");
        Assert.That(settings.Problems, Is.Empty);
        Assert.Multiple(() =>
        {
            Assert.That((shop.Name, shop.Password, shop.Limit, shop.OptionalLimit, shop.Store),
                Is.EqualTo(("Bikes", (string?)null, 7, (int?)null, Store.S3)));
            Assert.That(shop.Urls, Is.EqualTo(["a", "b"]));
            Assert.That(shop.Days, Is.EqualTo([DayOfWeek.Monday]));
            Assert.That(shop.Key, Is.EqualTo([1, 2]));
            Assert.That((shop.Mail.Host, shop.Mail.Port, shop.Servers.Single().Host), Is.EqualTo(("mail", 25, "one")));
        });
    }

    [TestCase("""{ "Limit": "secret" }""", "Shop:Limit has to be a whole number.")]
    [TestCase("""{ "Limit": "" }""", "Shop:Limit has to be a whole number.")]
    [TestCase("""{ "OptionalLimit": "x" }""", "Shop:OptionalLimit has to be a whole number.")]
    [TestCase("""{ "Price": "x" }""", "Shop:Price has to be a number.")]
    [TestCase("""{ "Enabled": "yes" }""", "Shop:Enabled has to be true or false.")]
    [TestCase("""{ "Store": 1 }""", "Shop:Store has to be one of Folder, S3.")]
    [TestCase("""{ "KeepFor": "a day" }""", "Shop:KeepFor has to be a length of time, such as 12:00:00 or 365.00:00:00.")]
    [TestCase("""{ "Name": null }""", "Shop:Name is null. Write a value, or leave the setting out.")]
    [TestCase("""{ "Limit": null }""", "Shop:Limit is null. Write a value, or leave the setting out.")]
    [TestCase("""{ "Urls": "http://a" }""",
        "Shop:Urls is a list, so its first value belongs to Shop:Urls:0, or Shop__Urls__0 as an environment variable.")]
    [TestCase("""{ "Sizes": [ 1, "x" ] }""", "Shop:Sizes:1 has to be a whole number.")]
    [TestCase("""{ "Days": [ "Tusday" ] }""", "Shop:Days:0 has to be one of Sunday, Monday, Tuesday, Wednesday, Thursday, Friday, Saturday.")]
    [TestCase("""{ "Mail": { "Port": "x" } }""", "Shop:Mail:Port has to be a whole number.")]
    [TestCase("""{ "Servers": [ {}, { "Port": "x" } ] }""", "Shop:Servers:1:Port has to be a whole number.")]
    [TestCase("""{ "Mail": "smtp.example.com" }""", "Shop:Mail is a group of settings, not a single value.")]
    public void A_wrong_value_is_named_without_its_text(string shop, string problem)
    {
        var settings = read(shop);
        Assert.That(settings.ReadSection<ShopSettings>("Shop").Limit, Is.EqualTo(5), "the default");
        Assert.That(settings.Problems, Is.EqualTo([problem]));
    }

    [Test]
    public void All_mistakes_are_found_and_each_is_there_once()
    {
        var settings = read("""{ "Limit": "x", "Mail": { "Port": "y" }, "Store": "Tape" }""");
        settings.ReadSection<ShopSettings>("Shop");
        settings.ReadSection<ShopSettings>("Shop");
        Assert.That(settings.ReadChoice<Store>("Shop:Store"), Is.EqualTo(Store.Folder));
        settings.Require("Shop:Store is \"S3\"", "Shop:Bucket", "Shop:Limit", "Shop:Region");
        Assert.That(settings.Problems, Is.EquivalentTo(new[]
        {
            "Shop:Limit has to be a whole number.",
            "Shop:Mail:Port has to be a whole number.",
            "Shop:Store has to be one of Folder, S3.",
            "Shop:Store is \"Tape\", but it has to be one of Folder, S3.",
            "Shop:Store is \"S3\", but Shop:Bucket is empty.",
            "Shop:Store is \"S3\", but Shop:Region is empty."
        }));
    }

    [TestCase("""{ "Store": "s3" }""", Store.S3, 0)]
    [TestCase("""{ "Store": " " }""", Store.Folder, 0)]
    [TestCase("""{ }""", Store.Folder, 0)]
    [TestCase("""{ "Store": 1 }""", Store.Folder, 1)]
    public void A_choice_is_read_by_name(string shop, object expected, int problems)
    {
        var settings = read(shop);
        Assert.That(settings.ReadChoice<Store>("Shop:Store"), Is.EqualTo(expected));
        Assert.That(settings.Problems, Has.Count.EqualTo(problems));
    }

    private static SettingsReader read(string shop) => new(new ConfigurationBuilder()
        .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes($$"""{ "Shop": {{shop}} }"""))).Build());
}
