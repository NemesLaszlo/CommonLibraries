using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Services.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Administration.Services.AppConfig.Logo;

// The application may have no store for a logo.
internal sealed class LogoService(IAdministrationDbContext db, AppConfigLoader loader, IAuditService audit, IAdministrationErrors errors, TimeProvider clock,
    ILogger<LogoService> log, ILogoStore? store = null) : ILogoService, IApplicationLogoService
{
    /// <summary>Where everybody can open the logo.</summary>
    public const string Path = "api/administration/logo";

    // Many web servers in front of an application refuse a request above 1 MB unless somebody changes that.
    private const int MaxSize = 512 * 1024;

    public string? Url => UrlOf(loader.Logo);

    public static string? UrlOf(string? key) => key == null ? null : $"/{Path}/{key}";

    public Task<ApplicationLogo?> OpenAsync(CancellationToken cancelToken = default) => openAsync(loader.Logo, cancelToken);

    public async Task<ApplicationLogo?> OpenAsync(string key, CancellationToken cancelToken)
    {
        var logo = key == loader.Logo ? await openAsync(key, cancelToken) : null;
        if (logo != null)
            return logo;

        // Somebody may have saved another logo on another node a moment ago. Then the old file is gone too.
        await loader.RefreshAsync(cancelToken);
        return key == loader.Logo ? await openAsync(key, cancelToken) : null;
    }

    public async Task SaveAsync(long version, Stream file, CancellationToken cancelToken)
    {
        if (store == null)
            throw errors.Create(AdministrationError.InvalidInput, "This application has no place for a logo");
        loader.RequireStored(errors);

        var content = await readAsync(file, cancelToken);
        var type = LogoType.OfContent(content)
            ?? throw errors.Create(AdministrationError.InvalidInput, "The file is not a picture in one of the forms PNG, JPEG, WebP and SVG");

        // The file is there before the row that names it, so nobody ever gets a logo without a file.
        var key = type.NewKey();
        await store.SaveAsync(key, new MemoryStream(content, writable: false), cancelToken);
        var old = await replaceAsync(version, key, cancelToken);

        await useAsync(old);
    }

    public async Task RemoveAsync(long version, CancellationToken cancelToken) => await useAsync(await changeAsync(version, null, cancelToken));

    public async Task DeleteFileAsync(string? key)
    {
        if (store == null || LogoType.OfKey(key) == null)
            return;
        try
        {
            await store.DeleteAsync(key!, CancellationToken.None);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "The file {Key} of a logo that is not used any more could not be deleted", key);
        }
    }

    private async Task<ApplicationLogo?> openAsync(string? key, CancellationToken cancelToken)
    {
        var type = LogoType.OfKey(key);
        if (store == null || type == null)
            return null;
        var content = await store.OpenAsync(key!, cancelToken);
        return content == null ? null : new ApplicationLogo(content, type.ContentType);
    }

    private async Task<byte[]> readAsync(Stream file, CancellationToken cancelToken)
    {
        // One byte more than allowed, to see that there is more.
        var content = new byte[MaxSize + 1];
        var length = await file.ReadAtLeastAsync(content, content.Length, throwOnEndOfStream: false, cancelToken);
        if (length > MaxSize)
            throw errors.Create(AdministrationError.InvalidInput, "The logo is larger than 512 KB");
        return content[..length];
    }

    /// <summary>Lets the row name another file. When that fails, the new file goes again.</summary>
    private async Task<string?> replaceAsync(long version, string key, CancellationToken cancelToken)
    {
        try
        {
            return await changeAsync(version, key, cancelToken);
        }
        catch (AppException)
        {
            await DeleteFileAsync(key);
            throw;
        }
        catch (Exception)
        {
            // When the connection breaks during the commit, nobody knows whether the row is there. So the file stays.
            log.LogWarning("A new logo was perhaps not saved. When it is not the one that people see, nobody uses its file {Key}", key);
            throw;
        }
    }

    /// <summary>Saves the key of the logo, or removes it when it is null, together with an entry of the audit.</summary>
    /// <returns>The key from before.</returns>
    private async Task<string?> changeAsync(long version, string? key, CancellationToken cancelToken)
    {
        await db.AddVersionAsync(clock, cancelToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        await db.CountAsync(version, clock, errors, cancelToken);

        var row = await db.StoredSettings.FirstOrDefaultAsync(s => s.Name == StoredSetting.Logo, cancelToken);
        var old = row?.Value;
        if (old == key)
            return null;

        if (key == null)
            db.StoredSettings.Remove(row!);
        else
        {
            if (row == null)
                row = db.StoredSettings.Add(new StoredSetting { Name = StoredSetting.Logo }).Entity;
            row.Value = key;
            row.Changed = clock.GetUtcNow().UtcDateTime;
        }

        audit.Add(key == null ? AdministrationAuditKind.LogoRemoved : AdministrationAuditKind.LogoChanged);
        await db.SaveChangesAsync(cancelToken);
        await transaction.CommitAsync(cancelToken);
        return old;
    }

    /// <summary>Lets this node use what was saved, also when the caller has left by now. The old file goes last.</summary>
    private async Task useAsync(string? old)
    {
        await loader.RefreshAsync(CancellationToken.None);
        await DeleteFileAsync(old);
    }
}
