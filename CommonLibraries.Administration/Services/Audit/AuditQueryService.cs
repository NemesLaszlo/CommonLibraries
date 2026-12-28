using System.Linq.Expressions;
using System.Text.Json;
using CommonLibraries.Accounts;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Models.Audit.DTOs;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Administration.Services.Audit;

internal sealed class AuditQueryService(IAdministrationDbContext db, IAccountsDbContext accounts, IAuditService audit) : IAuditQueryService
{
    public Task<PaginationDTO<AuditItemDTO>> ReadPageAsync(AuditPageDTO page, CancellationToken cancelToken) =>
        entriesOf(page).Select(e => new AuditItemDTO
        {
            Id = e.Id,
            At = e.At,
            Kind = e.Kind,
            ActorId = e.ActorId,
            ActorName = e.ActorName ?? accounts.Accounts.Where(a => a.Id == e.ActorId).Select(a => a.UserName).FirstOrDefault(),
            AccountId = e.AccountId,
            AccountName = accounts.Accounts.Where(a => a.Id == e.AccountId).Select(a => a.UserName).FirstOrDefault(),
            Target = e.Target
        }).PerformQuery(page, cancelToken);

    public async Task<AuditEntryDTO?> FindAsync(Guid id, CancellationToken cancelToken) =>
        await db.AuditEntries.Where(e => e.Id == id).Select(row()).SingleOrDefaultAsync(cancelToken) is not { } entry ? null : new AuditEntryDTO
        {
            Id = entry.Id,
            At = entry.At,
            Kind = entry.Kind,
            ActorId = entry.ActorId,
            ActorName = entry.ActorName,
            AccountId = entry.AccountId,
            AccountName = entry.AccountName,
            Target = entry.Target,
            Server = entry.Server,
            RequestId = entry.RequestId,
            Changes = JsonElement.Parse(entry.Changes ?? "[]")
        };

    public async Task<IAsyncEnumerable<AuditRow>> ExportAsync(AuditFilterDTO filter, CancellationToken cancelToken)
    {
        audit.Add(AdministrationAuditKind.AuditExported, changes: changesOf(filter));
        await db.SaveChangesAsync(cancelToken);
        return entriesOf(filter).Select(row()).AsAsyncEnumerable();
    }

    private Expression<Func<AuditEntry, AuditRow>> row() => e => new AuditRow(e.Id, e.At, e.Kind, e.ActorId,
        e.ActorName ?? accounts.Accounts.Where(a => a.Id == e.ActorId).Select(a => a.UserName).FirstOrDefault(), e.AccountId,
        accounts.Accounts.Where(a => a.Id == e.AccountId).Select(a => a.UserName).FirstOrDefault(), e.Target, e.Server, e.RequestId, e.Changes);

    private IQueryable<AuditEntry> entriesOf(AuditFilterDTO filter)
    {
        var entries = db.AuditEntries.AsNoTracking();
        if (kindsOf(filter) is { Length: > 0 } kinds)
            entries = entries.Where(e => kinds.Contains(e.Kind));
        if (filter.ActorId is { } actor)
            entries = entries.Where(e => e.ActorId == actor);
        if (filter.AccountId is { } account)
            entries = entries.Where(e => e.AccountId == account);
        if (utc(filter.From) is { } from)
            entries = entries.Where(e => e.At >= from);
        if (utc(filter.To) is { } to)
            entries = entries.Where(e => e.At < to);
        if (filter.Search?.Trim() is { Length: > 0 } search)
            entries = containing(entries, search);
        return filter.OrderByAsc
            ? entries.OrderBy(e => e.At).ThenBy(e => e.Id)
            : entries.OrderByDescending(e => e.At).ThenByDescending(e => e.Id);
    }

    /// <summary>
    /// Upper case does not count. Some databases know only the letters from A to Z when they make a text lower case, so the other letters
    /// are also compared as they were typed.
    /// </summary>
    private IQueryable<AuditEntry> containing(IQueryable<AuditEntry> entries, string search)
    {
        var lower = search.ToLowerInvariant();
        var asTyped = string.Concat(search.Select(c => char.IsAsciiLetterUpper(c) ? char.ToLowerInvariant(c) : c));
#pragma warning disable CA1304, CA1311, CA1862 // This becomes SQL, where there is no culture and no comparison to choose.
        var named = accounts.Accounts.Where(a => a.UserName.ToLower().Contains(lower) || a.UserName.ToLower().Contains(asTyped))
            .Select(a => (Guid?)a.Id);
        return entries.Where(e => named.Contains(e.ActorId) || named.Contains(e.AccountId)
            || e.ActorName!.ToLower().Contains(lower) || e.ActorName!.ToLower().Contains(asTyped)
            || e.Target!.ToLower().Contains(lower) || e.Target!.ToLower().Contains(asTyped));
#pragma warning restore CA1304, CA1311, CA1862
    }

    /// <summary>The filter for the audit. The text of a search stays out, because it is often the name of a person.</summary>
    private static List<AuditChange> changesOf(AuditFilterDTO filter)
    {
        var changes = new List<AuditChange>();
        if (!string.IsNullOrWhiteSpace(filter.Search))
            changes.Add(AuditChange.WithoutValues(nameof(filter.Search)));
        add(nameof(filter.Kinds), kindsOf(filter) is { Length: > 0 } kinds ? string.Join(", ", kinds) : null);
        add(nameof(filter.ActorId), filter.ActorId);
        add(nameof(filter.AccountId), filter.AccountId);
        add(nameof(filter.From), utc(filter.From));
        add(nameof(filter.To), utc(filter.To));
        return changes;

        void add(string field, object? value)
        {
            if (value != null)
                changes.Add(new AuditChange(field, null, value));
        }
    }

    // A query string such as "kinds=" has an empty one.
    private static string[] kindsOf(AuditFilterDTO filter) => [.. filter.Kinds.Where(k => !string.IsNullOrEmpty(k))];

    // ASP.NET Core has turned a time with an offset into UTC already.
    private static DateTime? utc(DateTime? time) => time == null ? null : DateTime.SpecifyKind(time.Value, DateTimeKind.Utc);
}
