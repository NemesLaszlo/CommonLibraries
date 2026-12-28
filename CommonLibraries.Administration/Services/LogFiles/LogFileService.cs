using System.Text;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Models.LogFiles.DTOs;
using CommonLibraries.Administration.Services.Audit;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Administration.Services.LogFiles;

internal sealed class LogFileService(LogFileStore store, LogFileTarget target, LogFileCheck check, ServerName server,
    IAdministrationDbContext db, IAuditService audit, IAdministrationErrors errors, IHttpContextAccessor http, TimeProvider clock) : ILogFileService
{
    // An error is written down when its request ends. The first lines of the request are older.
    private static readonly TimeSpan longestRequest = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan oneEntryPer = TimeSpan.FromHours(1);

    public LogFilesDTO ReadPage(LogFilePageDTO page)
    {
        var files = filesOf(page).ToList();
        return new LogFilesDTO
        {
            AnsweredBy = server.Value,
            Enabled = check.Off == null,
            Reason = check.Off?.ToString(),
            Offset = page.Offset ?? 0,
            Count = page.Count,
            TotalItemCount = files.Count,
            Items = files.Skip(page.Offset ?? 0).Take(page.Count!.Value)
                .Select(f => new LogFileDTO { Name = f.Name, Server = f.Server, Size = f.Size, Modified = f.Modified })
        };
    }

    public async Task<LogFilePartDTO> ReadPartAsync(string name, long? before, CancellationToken cancelToken)
    {
        var file = store.All().FirstOrDefault(f => f.Name == name) ?? throw notHere(name);
        var reader = SignedInUser.AccountOf(http.HttpContext?.User);
        var since = clock.GetUtcNow().UtcDateTime - oneEntryPer;
        if (!await db.AuditEntries.AnyAsync(e => e.ActorId == reader && e.At > since && e.Kind == nameof(AdministrationAuditKind.LogFileViewed) &&
                e.Target == file.Name, cancelToken))
        {
            audit.Add(AdministrationAuditKind.LogFileViewed, target: file.Name);
            await db.SaveChangesAsync(cancelToken);
        }
        await using var stream = LogFileStore.Open(file) ?? throw notHere(name);
        return await LogFilePart.ReadAsync(file, stream, before, cancelToken);
    }

    public async Task<LogSearchResultDTO> SearchAsync(LogSearchDTO search, CancellationToken cancelToken)
    {
        var id = LogLineFormat.IdOf(search.RequestId);
        audit.Add(AdministrationAuditKind.LogFilesSearched,
            changes: AuditChanges.OfFilter(null, (nameof(search.RequestId), id), (nameof(search.At), search.At.AsUtc())));
        await db.SaveChangesAsync(cancelToken);
        var error = await db.ApiErrors.Where(e => e.RequestId == search.RequestId).OrderByDescending(e => e.At).Select(e => new { e.At, e.Server })
            .FirstOrDefaultAsync(cancelToken);
        var files = store.All();
        if (error != null)
            files = [.. files.Where(f => f.Server == LogServer.Clean(error.Server))];
        var serverNotHere = files.Count == 0 ? error?.Server : null;
        if ((search.At.AsUtc() ?? error?.At) is { } at)
            files = filesAround(files, at);
        var found = new LogFileSearch(clock);
        await found.FindAsync(id, files, cancelToken);
        return new LogSearchResultDTO
        {
            AnsweredBy = server.Value,
            Files = found.Files,
            Entries = found.Entries,
            Cut = found.IsCut,
            SearchedBackTo = found.SearchedBackTo,
            ServerNotHere = serverNotHere
        };
    }

    public async Task<IReadOnlyList<LogFile>> StartDownloadAsync(LogDownloadDTO download, CancellationToken cancelToken)
    {
        List<LogFile> files;
        if (download.Names.Length > 0)
        {
            var all = store.All().ToDictionary(f => f.Name);
            files = [.. download.Names.Distinct().Select(name => all.GetValueOrDefault(name) ?? throw notHere(name))];
        }
        else
            files = [.. filesOf(download)];
        if (files.Count == 0)
            throw errors.Create(AdministrationError.NotFound, "This server has no such log files", new { AnsweredBy = server.Value });
        audit.Add(AdministrationAuditKind.LogFilesDownloaded, changes:
        [
            .. AuditChanges.OfFilter(null, (nameof(download.Server), download.Server), (nameof(download.From), download.From.AsUtc()),
                (nameof(download.To), download.To.AsUtc()), ("Files", files.Count)),
            .. listOf(download.Names)
        ]);
        await db.SaveChangesAsync(cancelToken);
        return files;
    }

    /// <summary>The files that have lines of this time.</summary>
    private IEnumerable<LogFile> filesOf(LogFileFilterDTO filter)
    {
        IEnumerable<LogFile> files = store.All();
        if (filter.Server is { Length: > 0 } wanted)
            files = files.Where(f => f.Server == LogServer.Clean(wanted));
        if (filter.From.AsUtc() is { } from)
            files = files.Where(f => f.Modified >= from);
        if (filter.To.AsUtc() is { } to)
            files = files.Where(f => f.Modified < to || startOf(f) < to);
        return files;
    }

    /// <summary>When the first entry of a file was written. Nobody knows it of a file without one, so that counts as always.</summary>
    private static DateTime startOf(LogFile file)
    {
        using var stream = LogFileStore.Open(file);
        var bytes = new byte[32];
        var count = stream?.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false) ?? 0;
        return LogLineFormat.TryReadTime(Encoding.UTF8.GetString(bytes, 0, count), out var at) ? at : DateTime.MinValue;
    }

    /// <summary>Of each server, the file that was written at this time and the next one. The order stays.</summary>
    private static List<LogFile> filesAround(IReadOnlyList<LogFile> files, DateTime at)
    {
        var chosen = files.Where(f => f.Modified >= at - longestRequest).GroupBy(f => f.Server)
            .SelectMany(ofServer => ofServer.TakeLast(2)).ToHashSet();
        return [.. files.Where(chosen.Contains)];
    }

    // A value of the audit has room for three names, so there are several values.
    private static IEnumerable<AuditChange> listOf(IEnumerable<string> names) =>
        names.Distinct().Chunk(3).Select(some => new AuditChange("Names", null, string.Join(", ", some)));

    /// <summary>Tells the server that answered and the one the file belongs to. Without a shared folder they are often not the same.</summary>
    private AppException notHere(string name) => errors.Create(AdministrationError.NotFound, "This server has no such log file",
        new { AnsweredBy = server.Value, Server = target.ServerOf(name) });
}
