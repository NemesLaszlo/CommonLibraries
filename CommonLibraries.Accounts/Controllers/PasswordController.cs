using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Filters;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Models.Login.DTOs;
using CommonLibraries.Accounts.Services.Login;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Accounts.Services.Mail;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>New passwords.</summary>
[ApiController]
[Route("api/account/password")]
[CheckInput]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class PasswordController(ILocalPasswordService passwords, IPasswordCheckService check, IAttemptLimitService limits,
    ISessionService sessions, IAccountMailService mails, IOptions<LoginSettings> settings, IAccountErrors errors) : ControllerBase
{
    /// <summary>Sends a link to a new password. The answer is the same whether there is such an account or not.</summary>
    [HttpPost("forgot")]
    [AllowAnonymous]
    public async Task<IActionResult> Forgot(SendLinkDTO account, CancellationToken cancelToken)
    {
        if (!settings.Value.Local.Enabled || !mails.CanSendLinks)
            throw errors.Create(AccountError.NotAllowed, "Passwords cannot be reset by email here");
        if (!await limits.TryRequestAsync(AccountAttemptKind.PasswordReset, ClientAddress.HashOf(HttpContext), cancelToken))
            throw errors.Create(AccountError.TooManyRequests, "Too many requests from here. Try again later");
        mails.Send(Request, AccountTokenPurpose.ResetPassword, account.UserNameOrEmail);
        return NoContent();
    }

    /// <summary>Sets a new password with the token of a link. All sessions of the account end.</summary>
    [HttpPost("reset")]
    [AllowAnonymous]
    public async Task<IActionResult> Reset(ResetPasswordDTO reset, CancellationToken cancelToken)
    {
        await passwords.ResetAsync(reset.Token, reset.NewPassword, ClientAddress.HashOf(HttpContext), cancelToken);
        return NoContent();
    }

    /// <summary>Changes the own password. All other sessions end.</summary>
    [HttpPut]
    [Authorize(AuthenticationSchemes = SignedInUser.Scheme)]
    [AllowIncompleteProfile]
    public async Task<IActionResult> Change(ChangePasswordDTO change, CancellationToken cancelToken)
    {
        var id = SignedInUser.AccountOf(User)!.Value;
        await check.CheckOwnAsync(id, change.Password, ClientAddress.HashOf(HttpContext), cancelToken);
        await passwords.ChangeAsync(id, change.NewPassword, cancelToken);
        await sessions.SignInAsync(HttpContext, id);
        return NoContent();
    }
}
