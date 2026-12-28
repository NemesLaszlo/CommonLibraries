using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Filters;
using CommonLibraries.Accounts.Models.Accounts.DTOs;
using CommonLibraries.Accounts.Models.Login.DTOs;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Accounts.Services.Mail;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>What the application's own fields belong to: the registration, and the profile of the signed-in user.</summary>
/// <typeparam name="TFields">The fields, or <see cref="NoFields"/>. As a type, they are checked and documented like all other input.</typeparam>
[ApiController]
[Route("api/account")]
[ProfileName]
[CheckInput]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class ProfileController<TFields>(IAccountsDbContext db, ILocalAccountService accounts, ISignedInUserService users,
    IAccountMailService mails, IOptions<LoginSettings> settings, IAccountErrors errors, IAccountProfile<TFields>? profile = null)
    : ControllerBase where TFields : class
{
    /// <summary>
    /// Creates an account and signs in. When the settings ask for a confirmed address, the answer is 202 without a user: the link is
    /// on its way, and the login works after that.
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType<SignedInUserDTO>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Register(RegisterDTO<TFields> account, CancellationToken cancelToken)
    {
        var id = await accounts.RegisterAsync(account.UserName, account.Email, account.Password, id => saveAsync(id, account.Profile, cancelToken),
            ClientAddress.HashOf(HttpContext), cancelToken);
        mails.SendConfirmation(Request, id);
        return settings.Value.Local.RequireConfirmedEmail ? Accepted() : Ok(await users.SignInAsync(HttpContext, id, cancelToken));
    }

    /// <summary>Changes the display name, or saves the application's own fields, or both.</summary>
    [HttpPut("profile")]
    [Authorize(AuthenticationSchemes = SignedInUser.Scheme)]
    [AllowIncompleteProfile]
    public async Task<SignedInUserDTO> UpdateProfile(UpdateProfileDTO<TFields> changes, CancellationToken cancelToken)
    {
        var id = SignedInUser.AccountOf(User)!.Value;
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        // It can have been deleted since the request began. While it is locked, nobody deletes it.
        if (await db.LockAccountAsync(id, cancelToken) == null)
            throw errors.Create(AccountError.NotSignedIn, "Sign in first");
        if (changes.DisplayName?.Trim() is { } name)
            await db.Accounts.Where(a => a.Id == id).ExecuteUpdateAsync(set => set.SetProperty(a => a.DisplayName, name), cancelToken);
        await saveAsync(id, changes.Profile, cancelToken);
        await transaction.CommitAsync(cancelToken);
        return await users.ReadAsync(id, cancelToken);
    }

    private Task saveAsync(Guid accountId, TFields? fields, CancellationToken cancelToken) =>
        fields == null || profile == null ? Task.CompletedTask : profile.SaveAsync(accountId, fields, cancelToken);
}
