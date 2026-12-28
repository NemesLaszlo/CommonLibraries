using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Administration.Services.AppConfig.LogLevels;
using CommonLibraries.Administration.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>Brings the saved settings from the database into the configuration of this node.</summary>
internal sealed class AppConfigLoader(SettingFields fields, AppConfigProvider source, IAppLogLevelService levels, IOptions<AppConfigSettings> page,
    IServiceScopeFactory scopes, ILogger<AppConfigLoader> log) : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _version;

    /// <summary>False when the file or the environment says that saved settings do not count.</summary>
    public bool UseStored { get; } = page.Value.UseStored;

    /// <summary>What counts on this node.</summary>
    public SettingValues Current { get; private set; } = new([], source.Others, new Dictionary<string, string>());

    /// <summary>The key of the logo that counts on this node, or null.</summary>
    public string? Logo { get; private set; }

    /// <summary>True when the database did not answer the last time, so another node may have saved newer settings.</summary>
    public bool IsBehind { get; private set; }

    /// <summary>Loads the settings for the first time.</summary>
    public async Task StartAsync(CancellationToken cancelToken)
    {
        if (!UseStored)
        {
            log.LogWarning("Settings that administrators saved do not count, because {Setting} is false",
                $"{AppConfigSettings.Section}:{nameof(AppConfigSettings.UseStored)}");
            return;
        }

        source.Join();
        await loadAsync(cancelToken);
        if (Current.Counting.Count > 0)
            log.LogInformation("Settings that administrators saved win over the file and the environment: {Settings}", namesOf(Current.Counting.Keys));
    }

    /// <summary>Loads the settings when somebody has saved new ones. When the database does not answer, the values stay as they are.</summary>
    public async Task RefreshAsync(CancellationToken cancelToken)
    {
        if (!UseStored)
            return;
        try
        {
            await loadAsync(cancelToken);
            if (IsBehind)
                log.LogInformation("The saved settings can be read again");
            IsBehind = false;
        }
        catch (Exception ex) when (!cancelToken.IsCancellationRequested)
        {
            // The log gets one line, not one for every attempt.
            if (!IsBehind)
                log.LogWarning(ex, "The saved settings cannot be read, so changes of other nodes are missing here until this works again");
            IsBehind = true;
        }
    }

    /// <summary>Refuses to save something on a node where it would not count.</summary>
    /// <exception cref="AppException">Saved settings do not count here.</exception>
    public void RequireStored(IAdministrationErrors errors)
    {
        if (!UseStored)
            throw errors.Create(AdministrationError.InvalidInput, "Saved settings do not count on this server, so it takes no new ones. " +
                "Administration:Settings:UseStored is false");
    }

    public void Dispose() => _lock.Dispose();

    private async Task loadAsync(CancellationToken cancelToken)
    {
        await _lock.WaitAsync(cancelToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<IAdministrationDbContext>();

            // The number is read before the values. When somebody saves in between, it is an old one, and the next time loads them again.
            var version = await db.StoredSettings.Where(s => s.Name == StoredSetting.Version).Select(s => s.Value).FirstOrDefaultAsync(cancelToken) ?? "";
            if (version == _version)
                return;

            var rows = await db.StoredSettings.AsNoTracking().Where(s => s.Name != StoredSetting.Version).ToListAsync(cancelToken);
            var stored = rows.ToTexts();
            Logo = fields.TakeLogo(stored);
            use(new SettingValues(fields.Groups, source.Others, stored));
            _version = version;
        }
        finally
        {
            _lock.Release();
        }
    }

    private void use(SettingValues values)
    {
        var before = Current;
        Current = values;
        warnOfIgnored(before);

        var changed = values.Counting.Keys.Union(before.Counting.Keys, StringComparer.OrdinalIgnoreCase)
            .Where(name => values.Counting.GetValueOrDefault(name) != before.Counting.GetValueOrDefault(name)).ToArray();
        if (changed.Length == 0)
            return;

        try
        {
            source.Replace(values.Counting);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "The new settings count, but code of the application that listens to changes failed");
        }

        if (changed.Any(name => name.StartsWith(LogLevelSettings.Section, StringComparison.OrdinalIgnoreCase)))
            levels.Apply();

        // At the start, another line says which settings win.
        if (_version != null)
            log.LogInformation("Settings changed: {Settings}", namesOf(changed));
    }

    /// <summary>Names the saved settings that do not count, each of them once.</summary>
    private void warnOfIgnored(SettingValues before)
    {
        foreach (var (name, reason) in Current.Ignored.Where(i => !before.Ignored.ContainsKey(i.Key)))
            log.LogWarning("The saved value of the setting {Setting} does not count, and the default applies: {Reason} Save it again or reset it on " +
                "the app configuration page.", name, reason);
        foreach (var name in Current.Unknown.Except(before.Unknown))
            log.LogWarning("The saved setting {Setting} does not count, because this version of the application does not have it. Reset it on the " +
                "app configuration page when no other version needs it", name);
    }

    private static string namesOf(IEnumerable<string> names) => string.Join(", ", names.Order(StringComparer.Ordinal));
}
