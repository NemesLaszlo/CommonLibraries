using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Requests;
using CommonLibraries.Accounts.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Endpoints;

/// <summary>The signed-in user and their sessions.</summary>
[ApiController]
[Route("api/account")]
[Authorize(AuthenticationSchemes = SignedInUser.Scheme)]
[AllowIncompleteProfile]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class SessionsController(IAccountsDbContext db, AccountSessions sessions, IAccountErrors errors, IOwnFields? fields = null) : ControllerBase
{
    private Guid accountId => SignedInUser.AccountOf(User)!.Value;

    /// <summary>Who is signed in.</summary>
    [HttpGet("me")]
    public async Task<SignedInUserDTO> GetMe(CancellationToken cancelToken)
    {
        var id = accountId;
        var account = await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == id, cancelToken);
        return new SignedInUserDTO
        {
            Id = account.Id,
            UserName = account.UserName,
            DisplayName = account.DisplayName,
            Email = account.Email,
            EmailConfirmed = account.EmailKey != null && account.ReservedEmailKey == account.EmailKey,
            Roles = SignedInUser.RolesOf(User),
            ProfileComplete = fields == null || await fields.AreCompleteAsync(account.Id, cancelToken)
        };
    }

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
        var now = DateTime.UtcNow;
        var account = accountId;
        var current = SignedInUser.SessionOf(User);
        return await db.AccountSessions.Where(s => s.AccountId == account && s.Revoked == null && s.Ends > now)
            .OrderByDescending(s => s.LastSeen).ThenByDescending(s => s.Created)
            .Select(s => new SessionDTO { Id = s.Id, Created = s.Created, LastSeen = s.LastSeen, Ends = s.Ends, Current = s.Id == current })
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
