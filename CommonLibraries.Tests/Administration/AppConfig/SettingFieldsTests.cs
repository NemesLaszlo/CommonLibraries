using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Administration.AppConfig;

/// <summary>What an application may put on the app configuration page.</summary>
public class SettingFieldsTests
{
    public enum Order
    {
        Newest,
        Nearest
    }

    public class PhotoSettings : IValidatableObject
    {
        [System.ComponentModel.DataAnnotations.Range(1, 20)]
        public int PerMember { get; set; } = 6;

        public bool NeedApproval { get; set; } = true;

        public long Largest { get; set; } = 10;

        public decimal Price { get; set; } = 1.5m;

        public TimeSpan KeepFor { get; set; } = TimeSpan.FromDays(30);

        public Order Order { get; set; }

        public string Folder { get; set; } = "photos";

        [AuditWithoutValues]
        public string ReportTo { get; set; } = "";

        [ConfigurationKeyName("Label")]
        public string Title { get; set; } = "";

        public int? Limit { get; set; }

        public string[] Types { get; set; } = ["png"];

        public Nested Inner { get; set; } = new();

        public string ApiKey { get; set; } = "";

        public int Computed => PerMember * 2;

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Folder == "photos" && PerMember == 13)
                yield return new ValidationResult("Thirteen photos need another folder.");
        }
    }

    public class Nested
    {
        public int Size { get; set; }
    }

    public class OtherSettings
    {
        public int PerMember { get; set; }
    }

    private static SettingFields fieldsOf(string section, params Expression<Func<PhotoSettings, object?>>[] fields)
    {
        var all = new SettingFields(new ServiceCollection(), new ConfigurationManager());
        all.AddOfApplication(section, fields);
        return all;
    }

    private static ServiceProvider serve(Dictionary<string, string?> settings, out SettingFields fields)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        fields = new SettingFields(services, configuration);
        fields.AddOfApplication<PhotoSettings>("PhotoSettings", [s => s.PerMember, s => s.Order, s => s.Folder]);
        return services.BuildServiceProvider();
    }

    [Test]
    public void All_simple_types_can_be_on_the_page()
    {
        var fields = fieldsOf("Shop:Photos", s => s.PerMember, s => s.NeedApproval, s => s.Largest, s => s.Price, s => s.KeepFor, s => s.Order,
            s => s.Folder, s => s.ReportTo, s => s.Title).Groups.Single().Fields;
        Assert.That(fields.Select(f => f.Name), Is.EqualTo(["Shop:Photos:PerMember", "Shop:Photos:NeedApproval", "Shop:Photos:Largest", "Shop:Photos:Price",
            "Shop:Photos:KeepFor", "Shop:Photos:Order", "Shop:Photos:Folder", "Shop:Photos:ReportTo", "Shop:Photos:Label"]));
        Assert.That(fields.Where(f => f.WithoutValues).Select(f => f.Name), Is.EqualTo(["Shop:Photos:ReportTo"]));
    }

    [Test]
    public void The_class_is_bound_with_all_its_settings()
    {
        using var services = serve(new() { ["PhotoSettings:PerMember"] = "9", ["PhotoSettings:Inner:Size"] = "3" }, out _);
        var settings = services.GetRequiredService<IOptionsMonitor<PhotoSettings>>().CurrentValue;
        Assert.That((settings.PerMember, settings.Inner.Size), Is.EqualTo((9, 3)));
    }

    [TestCase("PerMember", "21", "PhotoSettings:PerMember: The field PerMember must be between 1 and 20.")]
    [TestCase("PerMember", "13", "PhotoSettings: Thirteen photos need another folder.")]
    [TestCase("Order", "7", "PhotoSettings:Order: Possible values: Newest, Nearest.")]
    [TestCase("Folder", "a\tb", "PhotoSettings:Folder: The text has a line break or another character that is not visible.")]
    public void The_rules_of_the_class_count_at_the_start_and_when_it_is_read(string setting, string value, string message)
    {
        using var services = serve(new() { [$"PhotoSettings:{setting}"] = value }, out var fields);
        Assert.That(fields.CheckDefaults, Throws.TypeOf<OptionsValidationException>().With.Message.EqualTo(message));
        Assert.That(() => services.GetRequiredService<IOptionsMonitor<PhotoSettings>>().CurrentValue,
            Throws.TypeOf<OptionsValidationException>().With.Message.EqualTo(message));
    }

    [Test]
    public void A_text_for_a_number_stops_the_start_and_names_the_setting()
    {
        using var services = serve(new() { ["PhotoSettings:PerMember"] = "many" }, out var fields);
        Assert.That(fields.CheckDefaults, Throws.InvalidOperationException.With.Message.Contains("PhotoSettings:PerMember"));
    }

    [Test]
    public void What_the_page_cannot_show_is_refused() => Assert.Multiple(() =>
    {
        assertRefused(() => fieldsOf("Photos", s => s.Types), "Photos:Types cannot be on the app configuration page, because it is a String[]");
        assertRefused(() => fieldsOf("Photos", s => s.Inner), "Photos:Inner cannot be on the app configuration page, because it is a Nested");
        assertRefused(() => fieldsOf("Photos", s => s.Limit), "Photos:Limit cannot be on the app configuration page");
        assertRefused(() => fieldsOf("Photos", s => s.Inner.Size), "is not a setting of PhotoSettings");
        assertRefused(() => fieldsOf("Photos", s => s.PerMember + 1), "is not a setting of PhotoSettings");
        assertRefused(() => fieldsOf("Photos", s => s.Computed), "Photos:Computed cannot be on the app configuration page, because its property cannot be set");
        assertRefused(() => fieldsOf("Photos", s => s.ApiKey), "Photos:ApiKey cannot be on the app configuration page, because its name is that of a credential");
        assertRefused(() => fieldsOf("Photos"), "Name the settings");
        assertRefused(() => fieldsOf(" ", s => s.PerMember), "name of their section");
    });

    [Test]
    public void A_setting_is_added_once()
    {
        assertRefused(() => fieldsOf("Photos", s => s.PerMember, s => s.PerMember), "Photos:PerMember was added twice");
        assertRefused(() => fieldsOf("Photos", s => s.PerMember).AddOfApplication<PhotoSettings>("Others", [s => s.Order]),
            "The settings of PhotoSettings were added twice");
        // The names of settings are the same in upper and lower case.
        assertRefused(() => fieldsOf("Photos", s => s.PerMember).AddOfApplication<OtherSettings>("PHOTOS", [s => s.PerMember]),
            "PHOTOS:PerMember was added twice");
    }

    [TestCase("LoginSettings")]
    [TestCase("loginsettings:Local")]
    [TestCase("HttpSettings")]
    [TestCase("CacheSettings")]
    [TestCase("SecurityHeaders")]
    [TestCase("DatabaseSettings")]
    [TestCase("ConnectionStrings")]
    [TestCase("Serilog:MinimumLevel")]
    [TestCase("Administration:App")]
    public void The_sections_of_the_libraries_are_refused(string section) =>
        assertRefused(() => fieldsOf(section, s => s.PerMember), $"The section '{section}' cannot be on the app configuration page");

    [Test]
    public void A_section_may_begin_like_one_of_the_libraries() => Assert.That(() => fieldsOf("LoginSettingsOfShop", s => s.PerMember), Throws.Nothing);

    [Test]
    public void The_full_name_fits_its_column()
    {
        var section = new string('s', StoredSetting.NameLength - nameof(PhotoSettings.PerMember).Length - 1);
        Assert.That(() => fieldsOf(section, s => s.PerMember), Throws.Nothing);
        assertRefused(() => fieldsOf($"{section}s", s => s.PerMember), "longer than 200 characters");
    }

    private static void assertRefused(Action add, string because) => Assert.That(() => add(), Throws.ArgumentException.With.Message.Contains(because));
}
