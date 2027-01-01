using System.Linq.Expressions;
using CommonLibraries.Accounts;
using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Administration.Models.ApiErrors.DTOs;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Services.Audit;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Administration.Services.ApiErrors;

internal sealed class ApiErrorQueryService(IAdministrationDbContext db, IAccountsDbContext accounts, IAuditService audit) : IApiErrorQueryService
{
    public Task<PaginationDTO<ApiErrorItemDTO>> ReadPageAsync(ApiErrorPageDTO page, CancellationToken cancelToken) =>
        errorsOf(page).Select(e => new ApiErrorItemDTO
        {
            Id = e.Id,
            At = e.At,
            Status = e.Status,
            Code = e.Code,
            Method = e.Method,
            Path = e.Path,
            AccountId = e.AccountId,
            UserName = accounts.Accounts.Where(a => a.Id == e.AccountId).Select(a => a.UserName).FirstOrDefault()
        }).PerformQuery(page, cancelToken);

    public Task<ApiErrorDTO?> FindAsync(Guid id, CancellationToken cancelToken) =>
        db.ApiErrors.Where(e => e.Id == id).Select(all()).SingleOrDefaultAsync(cancelToken);

    public Task<int> CountAsync(ApiErrorFilterDTO filter, CancellationToken cancelToken) => errorsOf(filter).CountAsync(cancelToken);

    public async Task<IAsyncEnumerable<ApiErrorDTO>> ExportAsync(ApiErrorFilterDTO filter, CancellationToken cancelToken)
    {
        audit.Add(AdministrationAuditKind.ApiErrorsExported, changes: AuditChanges.OfFilter(filter.Search,
            (nameof(filter.Codes), filter.Codes.WithoutEmpty()), (nameof(filter.Status), filter.Status), (nameof(filter.AccountId), filter.AccountId),
            (nameof(filter.Server), filter.Server), (nameof(filter.RequestId), filter.RequestId),
            (nameof(filter.From), filter.From.AsUtc()), (nameof(filter.To), filter.To.AsUtc())));
        await db.SaveChangesAsync(cancelToken);
        return errorsOf(filter).Select(all()).AsAsyncEnumerable();
    }

    private Expression<Func<ApiError, ApiErrorDTO>> all() => e => new ApiErrorDTO
    {
        Id = e.Id,
        At = e.At,
        Status = e.Status,
        Code = e.Code,
        Message = e.Message,
        ExceptionType = e.ExceptionType,
        Method = e.Method,
        Path = e.Path,
        AccountId = e.AccountId,
        UserName = accounts.Accounts.Where(a => a.Id == e.AccountId).Select(a => a.UserName).FirstOrDefault(),
        Server = e.Server,
        RequestId = e.RequestId
    };

    private IQueryable<ApiError> errorsOf(ApiErrorFilterDTO filter)
    {
        var errors = db.ApiErrors.AsNoTracking();
        if (filter.Codes.WithoutEmpty() is { Length: > 0 } codes)
            errors = errors.Where(e => codes.Contains(e.Code));
        if (filter.Status is { } status)
            errors = errors.Where(e => e.Status == status);
        if (filter.AccountId is { } account)
            errors = errors.Where(e => e.AccountId == account);
        if (filter.Server is { Length: > 0 } server)
            errors = errors.Where(e => e.Server == server);
        if (filter.RequestId is { Length: > 0 } request)
            errors = errors.Where(e => e.RequestId == request);
        if (filter.From.AsUtc() is { } from)
            errors = errors.Where(e => e.At >= from);
        if (filter.To.AsUtc() is { } to)
            errors = errors.Where(e => e.At < to);
        if (SearchText.Of(filter.Search) is { } search)
            errors = containing(errors, search);
        return filter.OrderByAsc
            ? errors.OrderBy(e => e.At).ThenBy(e => e.Id)
            : errors.OrderByDescending(e => e.At).ThenByDescending(e => e.Id);
    }

    private IQueryable<ApiError> containing(IQueryable<ApiError> errors, SearchText search)
    {
        var (lower, asTyped) = search;
#pragma warning disable CA1304, CA1311, CA1862 // This becomes SQL, where there is no culture and no comparison to choose.
        var named = accounts.Accounts.Where(a => a.UserName.ToLower().Contains(lower) || a.UserName.ToLower().Contains(asTyped))
            .Select(a => (Guid?)a.Id);
        return errors.Where(e => named.Contains(e.AccountId) || e.Path.ToLower().Contains(lower) || e.Path.ToLower().Contains(asTyped));
#pragma warning restore CA1304, CA1311, CA1862
    }
}
