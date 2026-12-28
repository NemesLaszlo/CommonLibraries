using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using CommonLibraries.Tests.Administration.LogFiles;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Core;
using Serilog.Events;

namespace CommonLibraries.Tests.Administration.AppConfig;

/// <summary>The levels of the log on the app configuration page.</summary>
public class AppLogLevelServiceTests
{
    private const string Default = "Serilog:MinimumLevel:Default";
    private const string Microsoft = "Serilog:MinimumLevel:Override:Microsoft";

    private AdministrationDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AdministrationDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    private Task<WebApplication> startAsync(TextSink sink, Dictionary<string, string?>? settings = null) =>
        AppConfigTestApp.StartAsync(_database, settings, builder: b =>
        {
            b.Common().ConfigureStandardLogging();
            b.Services.AddSingleton<ILogEventSink>(sink);
        });

    [Test]
    public async Task A_level_changes_without_a_restart_and_goes_back()
    {
        var sink = new TextSink();
        await using (var app = await startAsync(sink, new() { ["Serilog:MinimumLevel"] = "Warning" }))
        {
            var cookie = await app.SignInAdministratorAsync(_database);
            var page = await app.SettingsAsync(cookie);
            Assert.That(((string)page.Field(Default)["value"]!, (string)page.Field(Microsoft)["value"]!), Is.EqualTo(("Warning", "Warning")));
            Assert.That(page.Field(Default)["choices"]!.AsArray().Select(c => (string)c!), Is.EqualTo(Enum.GetNames<LogEventLevel>()));
            app.Logger.LogDebug("Before");
            page = await app.SaveAsync(cookie, new() { [Default] = "Debug", [Microsoft] = "Error" });
            Assert.That(((string)page.Field(Default)["value"]!, (string)page.Field(Default)["default"]!), Is.EqualTo(("Debug", "Warning")));
            app.Logger.LogDebug("Then");
            Assert.That(app.Services.GetRequiredService<ILogHelperService>().GetCurrentMinLevel(LogChannel.Microsoft), Is.EqualTo(LogEventLevel.Error));
            await using var scope = app.Services.CreateAsyncScope();
            var lines = await scope.ServiceProvider.GetServices<IStatusSource>().OfType<AppConfigStatus>().Single().GetAsync(default);
            Assert.That(lines.Single(l => l.Name == "LogLevels").Value, Is.EqualTo("Default Debug, Microsoft Error, System Debug"));
        }
        await using var restarted = await startAsync(sink, new() { ["Serilog:MinimumLevel"] = "Warning" });
        restarted.Logger.LogDebug("After the restart");
        await restarted.SaveAsync(await restarted.SignInAdministratorAsync(_database), resetAll: true);
        restarted.Logger.LogDebug("In the end");
        Assert.That(sink.Text, Does.Contain("Then").And.Contain("After the restart").And.Not.Contain("Before").And.Not.Contain("In the end"));
        Assert.That(sink.Text, Does.Contain("The log level \"Default\" changed from \"Warning\" to \"Debug\""));
    }

    [Test]
    public async Task A_level_that_nobody_chose_follows_the_general_one()
    {
        const string system = "Serilog:MinimumLevel:Override:System";
        await using var app = await startAsync(new TextSink());
        var cookie = await app.SignInAdministratorAsync(_database);
        await app.SaveAsync(cookie, new() { [Default] = "Error" });
        var page = await app.SaveAsync(cookie, new() { [Default] = "Debug", [system] = "Error" });
        Assert.That(((string)page.Field(system)["value"]!, (bool)page.Field(system)["stored"]!), Is.EqualTo(("Debug", false)), "sent as it was shown");
        page = await app.SaveAsync(cookie, new() { [system] = "Information" });
        Assert.That(((string)page.Field(system)["value"]!, (string)page.Field(system)["default"]!), Is.EqualTo(("Information", "Information")));
        Assert.That(await _database.StoredAsync(), Is.EqualTo([$"{Default}=Debug", $"{system}=Information"]));
    }

    [Test]
    public async Task Another_setting_leaves_a_level_alone_that_code_has_changed()
    {
        await using var app = await startAsync(new TextSink());
        var levels = app.Services.GetRequiredService<ILogHelperService>();
        levels.SetCurrentMinLevel(LogChannel.Default, LogEventLevel.Error);
        await app.SaveAsync(await app.SignInAdministratorAsync(_database), new() { ["PerDay"] = 9 });
        Assert.That(levels.GetCurrentMinLevel(LogChannel.Default), Is.EqualTo(LogEventLevel.Error));
    }

    [Test]
    public async Task Without_the_logging_of_the_library_the_page_has_none()
    {
        await using var app = await AppConfigTestApp.StartAsync(_database);
        var page = await app.SettingsAsync(await app.SignInAdministratorAsync(_database));
        Assert.That(page.ToJsonString(), Does.Not.Contain("Serilog"));
    }
}
