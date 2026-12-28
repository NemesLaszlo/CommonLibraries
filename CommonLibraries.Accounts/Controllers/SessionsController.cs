using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Models.Accounts.DTOs;
using CommonLibraries.Accounts.Models.Sessions.DTOs;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>The signed-in user and their sessions.</summary>
[ApiController]
[Route("api/account")]
[Authorize(AuthenticationSchemes = SignedInUser.Scheme)]
[AllowIncompleteProfile]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class SessionsController(IAccountsDbContext db, ISessionService sessions, ISignedInUserService users, IAccountErrors errors,
    TimeProvider clock) : ControllerBase
{
    private Guid accountId => SignedInUser.AccountOf(User)!.Value;

    /// <summary>Who is signed in.</summary>
    [HttpGet("me")]
    public Task<SignedInUserDTO> GetMe(CancellationToken cancelToken) => users.ReadAsync(accountId, cancelToken);

    /// <summary>Signs out here.</summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(SignedInUser.Scheme);
        return NoContent();
    }

    /// <summary>Where the user is signed in, the last one used first.</summary>
    [HttpGet("sessions")]
    public async Task<SessionDTO[]> GetSessions(CancellationToken cancelToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var account = accountId;
        var current = SignedInUser.SessionOf(User);
        return await db.AccountSessions.Where(s => s.AccountId == account && s.Revoked == null && s.Ends > now)
            .OrderByDescending(s => s.LastSeen).ThenByDescending(s => s.Created)
            .Select(s => new SessionDTO
            {
                Id = s.Id,
                Device = s.Device,
                Created = s.Created,
                LastSeen = s.LastSeen,
                Ends = s.Ends,
                Current = s.Id == current
            })
            .ToArrayAsync(cancelToken);
    }

    /// <summary>Signs out everywhere, here too.</summary>
    [HttpDelete("sessions")]
    public async Task<IActionResult> EndSessions(CancellationToken cancelToken)
    {
        await sessions.EndAllAsync(accountId, cancelToken);
        return await Logout();
    }

    /// <summary>Signs out somewhere else.</summary>
    [HttpDelete("sessions/{id:guid}")]
    public async Task<IActionResult> EndSession(Guid id, CancellationToken cancelToken)
    {
        if (!await sessions.EndAsync(accountId, id, cancelToken))
            throw errors.Create(AccountError.NotFound, "There is no such session");
        return id == SignedInUser.SessionOf(User) ? await Logout() : NoContent();
    }
}
