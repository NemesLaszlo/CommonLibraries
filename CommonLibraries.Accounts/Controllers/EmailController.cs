using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Filters;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Accounts.DTOs;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Models.Login.DTOs;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Accounts.Services.Mail;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>The email address of an account.</summary>
[ApiController]
[Route("api/account/email")]
[CheckInput]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class EmailController(IAccountEmailService emails, IPasswordCheckService check, IAttemptLimitService limits,
    IAccountMailService mails, IAccountErrors errors) : ControllerBase
{
    /// <summary>Proves an address with the token of a link.</summary>
    [HttpPost("confirm")]
    [AllowAnonymous]
    public async Task<IActionResult> Confirm(ConfirmEmailDTO link, CancellationToken cancelToken)
    {
        await emails.ConfirmAsync(link.Token, cancelToken);
        return NoContent();
    }

    /// <summary>Sends the link to confirm the address again. The answer is the same whether there is such an account or not.</summary>
    [HttpPost("resend")]
    [AllowAnonymous]
    public async Task<IActionResult> Resend(SendLinkDTO account, CancellationToken cancelToken)
    {
        if (!mails.CanSendLinks)
            throw errors.Create(AccountError.NotAllowed, "No emails can be sent now");
        await countAsync(cancelToken);
        mails.Send(Request, AccountTokenPurpose.ConfirmEmail, account.UserNameOrEmail);
        return NoContent();
    }

    /// <summary>Changes the own address, and sends a link to confirm the new one.</summary>
    [HttpPut]
    [Authorize(AuthenticationSchemes = SignedInUser.Scheme)]
    [AllowIncompleteProfile]
    public async Task<IActionResult> Change(ChangeEmailDTO change, CancellationToken cancelToken)
    {
        var id = SignedInUser.AccountOf(User)!.Value;
        var verifiedHash = await check.CheckOwnAsync(id, change.Password, ClientAddress.HashOf(HttpContext), cancelToken);
        await countAsync(cancelToken);
        if (await emails.ChangeOwnAsync(id, verifiedHash, change.Email, cancelToken))
            mails.SendConfirmation(Request, id);
        return NoContent();
    }

    private async Task countAsync(CancellationToken cancelToken)
    {
        if (!await limits.TryRequestAsync(AccountAttemptKind.EmailConfirmation, ClientAddress.HashOf(HttpContext), cancelToken))
            throw errors.Create(AccountError.TooManyRequests, "Too many requests from here. Try again later");
    }
}
