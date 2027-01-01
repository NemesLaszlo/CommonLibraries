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

    public Task<int> CountAsync(AuditFilterDTO filter, CancellationToken cancelToken) => entriesOf(filter).CountAsync(cancelToken);

    public async Task<IAsyncEnumerable<AuditRow>> ExportAsync(AuditFilterDTO filter, CancellationToken cancelToken)
    {
        audit.Add(AdministrationAuditKind.AuditExported, changes: AuditChanges.OfFilter(filter.Search,
            (nameof(filter.Kinds), filter.Kinds.WithoutEmpty()), (nameof(filter.ActorId), filter.ActorId), (nameof(filter.AccountId), filter.AccountId),
            (nameof(filter.From), filter.From.AsUtc()), (nameof(filter.To), filter.To.AsUtc())));
        await db.SaveChangesAsync(cancelToken);
        return entriesOf(filter).Select(row()).AsAsyncEnumerable();
    }

    private Expression<Func<AuditEntry, AuditRow>> row() => e => new AuditRow(e.Id, e.At, e.Kind, e.ActorId,
        e.ActorName ?? accounts.Accounts.Where(a => a.Id == e.ActorId).Select(a => a.UserName).FirstOrDefault(), e.AccountId,
        accounts.Accounts.Where(a => a.Id == e.AccountId).Select(a => a.UserName).FirstOrDefault(), e.Target, e.Server, e.RequestId, e.Changes);

    private IQueryable<AuditEntry> entriesOf(AuditFilterDTO filter)
    {
        var entries = db.AuditEntries.AsNoTracking();
        if (filter.Kinds.WithoutEmpty() is { Length: > 0 } kinds)
            entries = entries.Where(e => kinds.Contains(e.Kind));
        if (filter.ActorId is { } actor)
            entries = entries.Where(e => e.ActorId == actor);
        if (filter.AccountId is { } account)
            entries = entries.Where(e => e.AccountId == account);
        if (filter.From.AsUtc() is { } from)
            entries = entries.Where(e => e.At >= from);
        if (filter.To.AsUtc() is { } to)
            entries = entries.Where(e => e.At < to);
        if (SearchText.Of(filter.Search) is { } search)
            entries = containing(entries, search);
        return filter.OrderByAsc
            ? entries.OrderBy(e => e.At).ThenBy(e => e.Id)
            : entries.OrderByDescending(e => e.At).ThenByDescending(e => e.Id);
    }

    private IQueryable<AuditEntry> containing(IQueryable<AuditEntry> entries, SearchText search)
    {
        var (lower, asTyped) = search;
#pragma warning disable CA1304, CA1311, CA1862 // This becomes SQL, where there is no culture and no comparison to choose.
        var named = accounts.Accounts.Where(a => a.UserName.ToLower().Contains(lower) || a.UserName.ToLower().Contains(asTyped))
            .Select(a => (Guid?)a.Id);
        return entries.Where(e => named.Contains(e.ActorId) || named.Contains(e.AccountId)
            || e.ActorName!.ToLower().Contains(lower) || e.ActorName!.ToLower().Contains(asTyped)
            || e.Target!.ToLower().Contains(lower) || e.Target!.ToLower().Contains(asTyped));
#pragma warning restore CA1304, CA1311, CA1862
    }
}
