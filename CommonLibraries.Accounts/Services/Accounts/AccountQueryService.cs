using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Accounts.DTOs;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class AccountQueryService(IAccountsDbContext db, AppPermissions permissions, IAccountErrors errors) : IAccountQueryService
{
    public Task<PaginationDTO<AccountDTO>> ReadPageAsync(QueryAccountDTO query, CancellationToken cancelToken) =>
        rowsOf(query.Search?.Trim() is { Length: > 0 } search ? containing(search) : db.Accounts)
            .PerformQuery(query, rows => withListsAsync(rows, cancelToken), cancelToken, tieBreaker: nameof(AccountDTO.Id));

    public async Task<AccountDTO> ReadAsync(Guid accountId, CancellationToken cancelToken) =>
        (await withListsAsync(await rowsOf(db.Accounts.Where(a => a.Id == accountId)).ToArrayAsync(cancelToken), cancelToken)).SingleOrDefault()
            ?? throw errors.Create(AccountError.NotFound, "There is no such account");

    private static IQueryable<AccountDTO> rowsOf(IQueryable<Account> accounts) => accounts.Select(a => new AccountDTO
    {
        Id = a.Id,
        UserName = a.UserName,
        DisplayName = a.DisplayName,
        Email = a.Email,
        EmailConfirmed = a.ReservedEmailKey != null,
        Source = a.Source,
        Disabled = a.Disabled,
        Created = a.Created
    });

    private async Task<IEnumerable<AccountDTO>> withListsAsync(AccountDTO[] accounts, CancellationToken cancelToken)
    {
        var ids = accounts.Select(a => a.Id).ToArray();
        var stored = (await db.AccountPermissions.AsNoTracking().Where(p => ids.Contains(p.AccountId)).ToArrayAsync(cancelToken))
            .ToLookup(p => p.AccountId);
        var logins = (await db.AccountLogins.AsNoTracking().Where(l => ids.Contains(l.AccountId)).ToArrayAsync(cancelToken))
            .ToLookup(l => l.AccountId, l => l.Provider);
        foreach (var account in accounts)
        {
            account.Permissions = namesOf(stored[account.Id].Where(p => p.Source == AccountPermissionSource.Administrator));
            account.PermissionsFromDirectory = namesOf(stored[account.Id].Where(p => p.Source != AccountPermissionSource.Administrator));
            account.Logins = [.. logins[account.Id].Order(StringComparer.Ordinal)];
        }
        return accounts;
    }

    /// <summary>In the order of the enum. Names that the application does not have any more give nothing, so they are left out.</summary>
    private string[] namesOf(IEnumerable<AccountPermission> stored)
    {
        var names = stored.Select(p => permissions.Find(p.Permission)).ToHashSet();
        return [.. permissions.All.Where(names.Contains)];
    }

    /// <summary>
    /// Upper case does not count. Some databases know only the letters from A to Z when they make a text lower case, so the other letters
    /// are also compared as they were typed.
    /// </summary>
    private IQueryable<Account> containing(string search)
    {
        var lower = search.ToLowerInvariant();
        var asTyped = string.Concat(search.Select(c => char.IsAsciiLetterUpper(c) ? char.ToLowerInvariant(c) : c));
#pragma warning disable CA1304, CA1311, CA1862 // This becomes SQL, where there is no culture and no comparison to choose.
        return db.Accounts.Where(a => a.UserName.ToLower().Contains(lower) || a.UserName.ToLower().Contains(asTyped)
            || a.DisplayName.ToLower().Contains(lower) || a.DisplayName.ToLower().Contains(asTyped)
            || a.Email!.ToLower().Contains(lower) || a.Email!.ToLower().Contains(asTyped));
#pragma warning restore CA1304, CA1311, CA1862
    }
}
