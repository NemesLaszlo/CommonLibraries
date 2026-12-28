using System.Globalization;
using System.Text.Json;
using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Administration.Models.AppConfig.DTOs;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Services.Audit;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Administration.Services.AppConfig;

internal sealed class AppConfigService(IAdministrationDbContext db, SettingFields fields, AppConfigProvider source, AppConfigLoader loader,
    IAuditService audit, IAdministrationErrors errors, ServerName server, TimeProvider clock) : IAppConfigService
{
    public async Task<AppConfigDTO> ReadAsync(CancellationToken cancelToken)
    {
        var rows = await db.StoredSettings.AsNoTracking().ToListAsync(cancelToken);
        var version = rows.Find(r => r.Name == StoredSetting.Version);
        var stored = rows.Where(r => r != version).ToTexts();

        var values = valuesOf(stored);
        var defaults = valuesOf([]);

        return new AppConfigDTO
        {
            AnsweredBy = server.Value,
            Version = version == null ? 0 : long.Parse(version.Value, CultureInfo.InvariantCulture),
            UseStored = loader.UseStored,
            Groups =
            [
                .. fields.Groups.Select(group => new SettingGroupDTO
                {
                    Name = group.Section,
                    Fields = [.. group.Fields.Select(field => fieldOf(field, stored, values, defaults))]
                })
            ],
            Unknown = [.. values.Unknown]
        };
    }

    public async Task<AppConfigDTO> SaveAsync(SaveAppConfigDTO save, CancellationToken cancelToken)
    {
        var given = read(save.Values ?? []);
        await db.AddVersionAsync(clock, cancelToken);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancelToken))
        {
            await countAsync(save.Version!.Value, cancelToken);
            var isChanged = await changeAsync(save, given, cancelToken);
            if (isChanged)
            {
                await db.SaveChangesAsync(cancelToken);
                await transaction.CommitAsync(cancelToken);
            }
        }

        // The values are saved, so this node loads them also when the caller has left by now.
        await loader.RefreshAsync(CancellationToken.None);
        return await ReadAsync(cancelToken);
    }

    private SettingFieldDTO fieldOf(SettingField field, Dictionary<string, string> stored, SettingValues values, SettingValues defaults)
    {
        var counting = loader.UseStored ? values : defaults;
        return new SettingFieldDTO
        {
            Name = field.Name,
            Type = field.Type.ToString(),
            Value = SettingField.JsonOf(counting[field]),
            Default = SettingField.JsonOf(defaults[field]),
            Stored = stored.ContainsKey(field.Name),
            Ignored = values.Ignored.GetValueOrDefault(field.Name),
            WithoutValues = field.WithoutValues,
            Min = SettingField.JsonOf(field.Smallest),
            Max = SettingField.JsonOf(field.Largest),
            MaxLength = field.MaxLength,
            Required = field.IsRequired,
            Choices = field.Choices
        };
    }

    /// <summary>Reads what the page sent, and refuses it when a value is wrong for itself.</summary>
    private Dictionary<SettingField, object> read(Dictionary<string, JsonElement> values)
    {
        if (values.Count > 0 && !loader.UseStored)
            throw errors.Create(AdministrationError.InvalidInput, "Saved settings do not count on this server, so it takes no new ones. " +
                "Administration:Settings:UseStored is false");

        var given = new Dictionary<SettingField, object>();
        var problems = new List<SettingProblem>();
        foreach (var (name, json) in values)
        {
            var group = fields.GroupOf(name);
            if (group == null)
            {
                problems.Add(new SettingProblem(name, "There is no such setting."));
                continue;
            }

            var field = group.Find(name)!;
            var value = field.Read(json);
            var problem = group.ProblemOf(field, value);
            if (problem == null)
                given[field] = value!;
            else
                problems.Add(new SettingProblem(field.Name, problem));
        }
        refuse(problems);
        return given;
    }

    /// <summary>Takes the next number. Of two who read the same one, only the first gets it, and the other one waits until then.</summary>
    private async Task countAsync(long version, CancellationToken cancelToken)
    {
        var old = version.ToString(CultureInfo.InvariantCulture);
        var next = (version + 1).ToString(CultureInfo.InvariantCulture);
        var now = clock.GetUtcNow().UtcDateTime;

        var updated = await db.StoredSettings.Where(s => s.Name == StoredSetting.Version && s.Value == old)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Value, next).SetProperty(s => s.Changed, now), cancelToken);
        if (updated == 0)
            throw errors.Create(AdministrationError.ChangedMeanwhile, "Somebody else has saved settings in the meantime. Load them again");
    }

    /// <summary>Changes the rows and writes down what changed. False when nothing is different.</summary>
    private async Task<bool> changeAsync(SaveAppConfigDTO save, Dictionary<SettingField, object> given, CancellationToken cancelToken)
    {
        var rows = await db.StoredSettings.Where(s => s.Name != StoredSetting.Version).ToListAsync(cancelToken);
        var stored = rows.ToTexts();
        var before = valuesOf(stored);

        var wanted = wantedOf(save, given, stored, before);
        var changed = wanted.Keys.Union(stored.Keys, StringComparer.OrdinalIgnoreCase)
            .Where(name => wanted.GetValueOrDefault(name) != stored.GetValueOrDefault(name)).Order(StringComparer.Ordinal).ToArray();
        if (changed.Length == 0)
            return false;

        var after = valuesOf(wanted);
        if (loader.UseStored)
            check(given.Keys, changed, before, after);

        foreach (var name in changed)
            write(rows, name, wanted.GetValueOrDefault(name));
        audit.Add(given.Count > 0 ? AdministrationAuditKind.AppConfigChanged : AdministrationAuditKind.AppConfigReset,
            changes: changed.Select(name => changeOf(name, stored, before, after)));
        return true;
    }

    /// <summary>The texts that shall be stored after this save: first the resets, then the new values.</summary>
    private Dictionary<string, string> wantedOf(SaveAppConfigDTO save, Dictionary<SettingField, object> given, Dictionary<string, string> stored,
        SettingValues before)
    {
        var wanted = new Dictionary<string, string>(save.ResetAll ? [] : stored, StringComparer.OrdinalIgnoreCase);
        foreach (var name in save.Reset ?? [])
            wanted.Remove(name ?? "");

        // A page may send all its fields. What nobody changed goes on following the file, or in the case of a log level the general one.
        var afterReset = valuesOf(wanted);
        foreach (var (field, value) in given)
        {
            var isShown = !stored.ContainsKey(field.Name) && value.Equals(before[field]);
            var isUnchanged = isShown || value.Equals(afterReset[field]);
            if (wanted.ContainsKey(field.Name) || !isUnchanged)
                wanted[field.Name] = SettingField.TextOf(value);
        }
        return wanted;
    }

    /// <summary>Refuses values that break a rule together with others. What was broken before does not keep anybody from a reset.</summary>
    private void check(IReadOnlyCollection<SettingField> given, string[] changed, SettingValues before, SettingValues after)
    {
        var problems = new List<SettingProblem>();
        foreach (var (group, broken) in after.Broken)
        {
            var isTouched = changed.Any(name => group.Find(name) != null);
            var isNew = !before.Broken.ContainsKey(group) || group.Fields.Any(given.Contains);
            if (isTouched && isNew)
                problems.AddRange(broken);
        }
        refuse(problems);
    }

    private void refuse(List<SettingProblem> problems)
    {
        if (problems.Count == 0)
            return;
        var messages = problems.GroupBy(p => p.Name).ToDictionary(p => p.Key, p => p.Select(problem => problem.Message).Distinct().ToArray());
        throw errors.Create(AdministrationError.InvalidInput, "Some settings are not valid. Nothing was saved", messages);
    }

    /// <summary>Stores the text of a setting, or removes it when the text is null.</summary>
    private void write(List<StoredSetting> rows, string name, string? text)
    {
        // Some databases can have several rows whose names differ only in upper and lower case.
        var own = rows.Where(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (text == null)
        {
            db.StoredSettings.RemoveRange(own);
            return;
        }

        var row = own.FirstOrDefault();
        if (row == null)
        {
            row = new StoredSetting { Name = name };
            db.StoredSettings.Add(row);
        }
        row.Value = text;
        row.Changed = clock.GetUtcNow().UtcDateTime;
    }

    private AuditChange changeOf(string name, Dictionary<string, string> stored, SettingValues before, SettingValues after)
    {
        var field = fields.GroupOf(name)?.Find(name);
        // Nobody knows any more whether the values of a setting that is gone may be read.
        if (field == null || field.WithoutValues)
            return AuditChange.WithoutValues(name);

        var old = before.Ignored.ContainsKey(name) ? stored[name] : before[field];
        return new AuditChange(field.Name, old, after[field]);
    }

    private SettingValues valuesOf(Dictionary<string, string> stored) => new(fields.Groups, source.Others, stored);
}
