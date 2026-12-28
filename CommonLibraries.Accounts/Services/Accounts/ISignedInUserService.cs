using CommonLibraries.Accounts.Models.Accounts.DTOs;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Reads the signed-in user for the answers of the endpoints.</summary>
internal interface ISignedInUserService
{
    /// <summary>Signs an account in, and returns it.</summary>
    Task<SignedInUserDTO> SignInAsync(HttpContext context, Guid accountId, CancellationToken cancelToken);

    /// <summary>Reads an account.</summary>
    /// <exception cref="AppException">It was deleted on another server, and this one has not noticed yet.</exception>
    Task<SignedInUserDTO> ReadAsync(Guid accountId, CancellationToken cancelToken);
}
