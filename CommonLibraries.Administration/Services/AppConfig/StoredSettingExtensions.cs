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
}
