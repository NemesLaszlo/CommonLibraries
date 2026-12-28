using CommonLibraries.AspNetCore.Services.LogHelperService;
using CommonLibraries.Tests.Administration.LogFiles;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Core;
using Serilog.Events;

namespace CommonLibraries.Tests.AspNetCore;

/// <summary>Sinks and other parts of the log that are among the services.</summary>
public class StandardLoggingTests
{
    [Test]
    public async Task A_sink_of_the_services_gets_the_log_without_credentials()
    {
        var sink = new TextSink();
        await using var app = build(sink, services => services.AddSingleton<ILogEventEnricher>(new AddsAddress()));
        app.Logger.LogInformation("Calling {Url} and {Added}", "https://example.com/?token=abc123", 1);
        Assert.That(sink.Properties["Url"], Does.Contain("token=***"));
        Assert.That(sink.Properties["Address"], Does.Contain("token=***"), "a value that the services add is redacted too");
    }

    [Test]
    public async Task Levels_of_the_services_do_not_replace_those_of_the_settings()
    {
        var sink = new TextSink();
        await using var app = build(sink, services => services.AddSingleton(new LoggingLevelSwitch(LogEventLevel.Verbose)));
        app.Logger.LogDebug("Too much");
        Assert.That(sink.Text, Is.Empty);
        app.Services.GetRequiredService<ILogHelperService>().SetCurrentMinLevel(LogChannel.Default, LogEventLevel.Debug);
        app.Logger.LogDebug("Wanted");
        Assert.That(sink.Text, Does.EndWith("DBG [] Wanted\n"));
    }

    private static WebApplication build(TextSink sink, Action<IServiceCollection> services)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Serilog:MinimumLevel:Default"] = "Information" });
        builder.Common().ConfigureStandardLogging();
        builder.Services.AddSingleton<ILogEventSink>(sink);
        services(builder.Services);
        return builder.Build();
    }

    private sealed class AddsAddress : ILogEventEnricher
    {
        public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory) =>
            logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("Address", "https://example.com/?token=def456"));
    }
}
