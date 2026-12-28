using System.Text.RegularExpressions;
using CommonLibraries.Administration;
using CommonLibraries.Administration.Services;
using CommonLibraries.Administration.Services.Audit;
using CommonLibraries.Administration.Settings;
using CommonLibraries.AspNetCore.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Administration;

public class AdministrationStartTests
{
    private enum ShopKind
    {
        ProductChanged,
        OrderShipped
    }

    private enum SameNameKind
    {
        accountDisabled
    }

    private enum LongNameKind
    {
        AKindWithANameThatIsMuchTooLongForTheColumnInTheTableOfTheAuditBecauseItHasMoreThanOneHundredCharactersIn
    }

    private AdministrationDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AdministrationDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    // Development checks at the start that every service can be made.
    [TestCase("Production")]
    [TestCase("Development")]
    public async Task It_starts_without_a_setting(string environment)
    {
        await using var app = await AdministrationTestApp.StartAsync(_database, environment: environment);
        Assert.That(app.Services.GetRequiredService<ServerName>().Value, Is.EqualTo(Environment.MachineName));
        Assert.That(app.Services.GetRequiredService<IOptionsMonitor<ApplicationSettings>>().CurrentValue.Name, Is.EqualTo("TestShop"),
            "the name given to AddAccounts");
    }

    [Test]
    public async Task Settings_win_over_the_names_of_application_and_computer()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database,
            new() { ["Administration:ServerName"] = "web-1", ["Administration:App:Name"] = "Corner Shop" });
        Assert.That(app.Services.GetRequiredService<ServerName>().Value, Is.EqualTo("web-1"));
        Assert.That(app.Services.GetRequiredService<IOptionsMonitor<ApplicationSettings>>().CurrentValue.Name, Is.EqualTo("Corner Shop"));
    }

    [Test]
    public void The_start_stops_without_InitializeAdministrationAsync() =>
        assertStops<InvalidOperationException>("InitializeAdministrationAsync()", initialize: false);

    [Test]
    public void The_start_stops_without_the_filters() =>
        assertStops<InvalidOperationException>("AddMvcFilters", b => b.Services.RemoveAll<RequestFilterSettings>());

    [Test]
    public void The_start_stops_without_the_filter_for_errors() => assertStops<InvalidOperationException>("ExceptionHandling",
        b => b.Services.Replace(ServiceDescriptor.Singleton(new RequestFilterSettings { SystemFilters = [] })));

    [Test]
    public void It_needs_the_accounts() => Assert.That(() => new ServiceCollection().Common().AddAdministration<TestError, AdministrationTestDbContext>(
        new ConfigurationManager(), null, AdministrationTestApp.MapError), Throws.InvalidOperationException.With.Message.Contains("AddAccounts"));

    [Test]
    public void It_needs_its_permissions()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationManager();
        services.Common().AddAccounts<TestError, AdministrationTestDbContext, TestPermission>(configuration, AccountsTestApp.Name,
            AccountsTestApp.MapError, TestPermissionTree.Tree);
        var error = Assert.Throws<ArgumentException>(() => services.Common().AddAdministration<TestError, AdministrationTestDbContext>(
            configuration, null, AdministrationTestApp.MapError));
        // These permissions have AuditReader and SuperAdmin.
        Assert.That(Regex.Matches(error!.Message, @"The permission (\w+) is missing").Select(m => m.Groups[1].Value),
            Is.EqualTo(["ErrorAuditReader", "LogFilesReader", "StatusReader"]));
    }

    [Test]
    public void Every_error_needs_a_code() => Assert.That(() => new AdministrationErrors<TestError>(error => error switch
    {
        AdministrationError.InvalidInput => TestError.InvalidInput,
        AdministrationError.NotFound => TestError.NotFound,
        _ => throw new ArgumentOutOfRangeException(nameof(error))
    }), Throws.InvalidOperationException.With.Message.EqualTo("The application has no code for AdministrationError.ChangedMeanwhile."));

    [Test]
    public async Task The_application_adds_its_own_kinds()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database, administration: a => a.AddAuditKinds<ShopKind>());
        var kinds = app.Services.GetRequiredService<AuditKinds>();
        Assert.That(kinds.All, Does.Contain("OrderShipped").And.Contain("AccountDisabled"));
        Assert.That(kinds.Contains(ShopKind.OrderShipped), Is.True);
        Assert.That(kinds.Contains((ShopKind)7), Is.False);
        Assert.That(kinds.Contains(SameNameKind.accountDisabled), Is.False);
    }

    [Test]
    public void Two_kinds_cannot_have_the_same_name() => assertStops<ArgumentException>(
        "AdministrationAuditKind.AccountDisabled and SameNameKind.accountDisabled have the same name", administration: a => a.AddAuditKinds<SameNameKind>());

    [Test]
    public void The_name_of_a_kind_fits_its_column() =>
        assertStops<ArgumentException>("longer than 100 characters", administration: a => a.AddAuditKinds<LongNameKind>());

    // The message has the full name of the setting.
    [TestCase("ServerName", "a-name-of-a-server-that-has-more-than-sixty-four-characters-in-it", "maximum length of '64'")]
    [TestCase("App:Name", "A name for an application with more than fifty characters", "maximum length of '50'")]
    [TestCase("App:Name", "two\nlines", "line break")]
    [TestCase("App:PrivacyUrl", "javascript:alert(1)", "https://")]
    [TestCase("App:TermsUrl", "mailto:help@example.com", "https://")]
    [TestCase("Audit:KeepFor", "29.00:00:00", "between 30.00:00:00 and 3650.00:00:00")]
    [TestCase("ApiErrors:KeepFor", "366.00:00:00", "between 1.00:00:00 and 365.00:00:00")]
    [TestCase("ApiErrors:MaxPerMinute", "0", "between 1 and 10000")]
    [TestCase("LogFiles:KeepFor", "00:00:00", "between 1.00:00:00 and 3650.00:00:00")]
    [TestCase("LogFiles:MaxFileSize", "50 bananas", "is not a size")]
    [TestCase("LogFiles:MaxFileSize", "10b", "at least 1kb")]
    [TestCase("LogFiles:MaxFiles", "0", "between 1 and 10000")]
    public async Task A_value_that_breaks_a_rule_stops_the_start(string setting, string value, string reason)
    {
        var error = await Assert.CatchAsync<OptionsValidationException>(async () =>
            await (await AdministrationTestApp.StartAsync(_database, new() { [$"Administration:{setting}"] = value })).DisposeAsync());
        Assert.That(error!.Message, Does.StartWith($"Administration:{setting}: ").And.Contains(reason));
    }

    private void assertStops<TException>(string because, Action<WebApplicationBuilder>? builder = null, Action<AdministrationBuilder>? administration = null,
        bool initialize = true) where TException : Exception =>
        Assert.That(async () => await (await AdministrationTestApp.StartAsync(_database, administration: administration, builder: builder,
            initialize: initialize)).DisposeAsync(), Throws.InstanceOf<TException>().With.Message.Contains(because));
}
