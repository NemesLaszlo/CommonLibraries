using System.Globalization;
using CommonLibraries.Administration.Models.AppConfig;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Administration.Services.AppConfig;

internal static class StoredSettingExtensions
{
    /// <summary>The saved texts by their names. Some databases have rows whose names differ only in upper and lower case; one of them counts.</summary>
    public static Dictionary<string, string> ToTexts(this IEnumerable<StoredSetting> rows) =>
        rows.OrderBy(r => r.Name, StringComparer.Ordinal).DistinctBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(r => r.Name, r => r.Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>Adds the row that counts the saves. Several servers may do it at the same time.</summary>
    public static async Task AddVersionAsync(this IAdministrationDbContext db, TimeProvider clock, CancellationToken cancelToken)
    {
        if (await db.StoredSettings.AnyAsync(s => s.Name == StoredSetting.Version, cancelToken))
            return;
        var row = new StoredSetting { Name = StoredSetting.Version, Value = "0", Changed = clock.GetUtcNow().UtcDateTime };
        db.StoredSettings.Add(row);
        try
        {
            await db.SaveChangesAsync(cancelToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            // Another server was faster.
        }
        db.StoredSettings.Entry(row).State = EntityState.Detached;
    }

    /// <summary>
    /// Takes the next number, inside the transaction of a save. Of two who read the same one, only the first gets it, and the other one
    /// waits until then.
    /// </summary>
    /// <exception cref="AppException">Somebody else has saved since.</exception>
    public static async Task CountAsync(this IAdministrationDbContext db, long version, TimeProvider clock, IAdministrationErrors errors,
        CancellationToken cancelToken)
    {
        var old = version.ToString(CultureInfo.InvariantCulture);
        var next = (version + 1).ToString(CultureInfo.InvariantCulture);
        var now = clock.GetUtcNow().UtcDateTime;

        var updated = await db.StoredSettings.Where(s => s.Name == StoredSetting.Version && s.Value == old)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Value, next).SetProperty(s => s.Changed, now), cancelToken);
        if (updated == 0)
            throw errors.Create(AdministrationError.ChangedMeanwhile, "Somebody else has saved settings in the meantime. Load them again");
    }
}
