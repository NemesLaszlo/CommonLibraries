using System.Net;
using System.Text.Json.Nodes;
using CommonLibraries.Administration;
using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Tests.Administration.AppConfig.Logo;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Administration.AppConfig;

/// <summary>An application with <see cref="DeliverySettings"/> on its app configuration page, and what an administrator does there.</summary>
internal static class AppConfigTestApp
{
    public const string Path = "api/administration/app-config";

    /// <param name="database">The database, which several servers can share.</param>
    /// <param name="settings">What the file says.</param>
    /// <param name="log">Receives the log.</param>
    /// <param name="builder">Other registrations.</param>
    /// <param name="sync">True when this node looks each second for settings that were saved on another one.</param>
    /// <param name="use">Other steps of the pipeline.</param>
    /// <param name="logos">The files of the store for the logo, or null for an application without one.</param>
    public static Task<WebApplication> StartAsync(AdministrationDatabase database, Dictionary<string, string?>? settings = null, TestLog? log = null,
        Action<WebApplicationBuilder>? builder = null, bool sync = false, Action<WebApplication>? use = null, TestLogoFiles? logos = null) =>
        AdministrationTestApp.StartAsync(database, new(settings ?? [])
        {
            ["ConfigSync:Enabled"] = $"{sync}",
            ["ConfigSync:IntervalSettings:Interval"] = "00:00:01"
        }, log: log, administration: a => add(a, logos), builder: b =>
        {
            if (logos != null)
                b.Services.AddSingleton(logos);
            builder?.Invoke(b);
        }, use: use);

    /// <summary>The settings as the application reads them.</summary>
    public static DeliverySettings Delivery(this WebApplication app) => app.Services.GetRequiredService<IOptionsMonitor<DeliverySettings>>().CurrentValue;

    public static Task<string> SignInAdministratorAsync(this WebApplication app, AdministrationDatabase database) =>
        app.SignInWithAsync(database, "SuperAdmin");

    /// <summary>What the page shows.</summary>
    public static async Task<JsonNode> SettingsAsync(this WebApplication app, string cookie)
    {
        using var response = await app.SendAsync(HttpMethod.Get, Path, cookie);
        return await readAsync(response);
    }

    /// <summary>Saves with the version that is there now. Returns the new state.</summary>
    /// <param name="app">The server.</param>
    /// <param name="cookie">The administrator.</param>
    /// <param name="values">New values by the names of the settings, without <c>DeliverySettings:</c>.</param>
    /// <param name="reset">Full names.</param>
    /// <param name="resetAll">True to reset all.</param>
    public static async Task<JsonNode> SaveAsync(this WebApplication app, string cookie, Dictionary<string, object?>? values = null, string[]? reset = null,
        bool resetAll = false)
    {
        using var response = await app.TrySaveAsync(cookie, values, reset, resetAll);
        return await readAsync(response);
    }

    /// <summary>Like <see cref="SaveAsync"/>, for a save that may be refused.</summary>
    public static async Task<HttpResponseMessage> TrySaveAsync(this WebApplication app, string cookie, Dictionary<string, object?>? values = null,
        string[]? reset = null, bool resetAll = false, long? version = null) =>
        await app.SendJsonAsync(HttpMethod.Put, Path, new
        {
            version = version ?? (long)(await app.SettingsAsync(cookie))["version"]!,
            values = values?.ToDictionary(v => v.Key.Contains(':') ? v.Key : $"{DeliverySettings.Section}:{v.Key}", v => v.Value),
            reset,
            resetAll
        }, cookie);

    /// <summary>A setting on the page, by its name with or without <c>DeliverySettings:</c>.</summary>
    public static JsonNode Field(this JsonNode page, string name) => page["groups"]!.AsArray().SelectMany(g => g!["fields"]!.AsArray())
        .Single(f => (string)f!["name"]! == (name.Contains(':') ? name : $"{DeliverySettings.Section}:{name}"))!;

    /// <summary>The rows without the one that counts, as <c>name=value</c>.</summary>
    public static async Task<string[]> StoredAsync(this AdministrationDatabase database)
    {
        await using var db = database.Open();
        return [.. (await db.StoredSettings.Where(s => s.Name != StoredSetting.Version).ToListAsync()).Select(s => $"{s.Name}={s.Value}").Order(StringComparer.Ordinal)];
    }

    /// <summary>Saves a value behind the back of the application, as another version of it did.</summary>
    public static async Task StoreAsync(this AdministrationDatabase database, params (string Name, string Value)[] rows)
    {
        await database.MigrateAsync();
        await database.AddAsync([.. rows.Select(r => new StoredSetting { Name = r.Name, Value = r.Value, Changed = DateTime.UtcNow })]);
    }

    /// <summary>The changes in the entries of the audit about settings, the oldest first, as <c>kind changes</c>.</summary>
    public static async Task<string[]> AppConfigAuditAsync(this AdministrationDatabase database)
    {
        await using var db = database.Open();
        return [.. (await db.AuditEntries.Where(e => e.Kind.StartsWith("AppConfig")).OrderBy(e => e.Id).ToListAsync()).Select(e => $"{e.Kind} {e.Changes}")];
    }

    /// <summary>Waits until something is so, for 20 seconds at most.</summary>
    public static async Task UntilAsync(Func<bool> condition, string what)
    {
        for (var i = 0; !condition(); i++)
        {
            Assert.That(i, Is.LessThan(400), what);
            await Task.Delay(50);
        }
    }

    private static void add(AdministrationBuilder administration, TestLogoFiles? logos)
    {
        administration.AddSettings<DeliverySettings>(DeliverySettings.Section,
            s => s.PerDay, s => s.Express, s => s.Volume, s => s.Price, s => s.Window, s => s.Kind, s => s.Carrier, s => s.Map, s => s.ReportTo);
        if (logos != null)
            administration.StoreLogoWith<TestLogoStore>();
    }

    private static async Task<JsonNode> readAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        return JsonNode.Parse(text)!;
    }
}
