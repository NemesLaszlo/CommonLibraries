using CommonLibraries.Accounts.Models.Accounts.DTOs;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Reads accounts for the page of the users.</summary>
internal interface IAccountQueryService
{
    /// <summary>One page of the accounts that fit.</summary>
    Task<PaginationDTO<AccountDTO>> ReadPageAsync(QueryAccountDTO query, CancellationToken cancelToken);

    /// <summary>One account.</summary>
    /// <exception cref="AppException"><see cref="AccountError.NotFound"/>: there is none any more.</exception>
    Task<AccountDTO> ReadAsync(Guid accountId, CancellationToken cancelToken);
}
