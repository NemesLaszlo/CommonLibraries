using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Login;
using CommonLibraries.Accounts.Login.Local;
using CommonLibraries.Accounts.Mail;
using CommonLibraries.Accounts.Requests;
using CommonLibraries.Accounts.Sessions;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Endpoints;

/// <summary>What the application's own fields belong to: the registration, and the profile of the signed-in user.</summary>
/// <typeparam name="TFields">The fields, or <see cref="NoFields"/>. As a type, they are checked and documented like all other input.</typeparam>
[ApiController]
[Route("api/account")]
[ProfileName]
[CheckInput]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class ProfileController<TFields>(IAccountsDbContext db, LocalAccounts accounts, SignedInUserReader users, AccountMails mails,
    IOptions<LoginSettings> settings, IAccountProfile<TFields>? profile = null) : ControllerBase where TFields : class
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
        if (changes.DisplayName?.Trim() is { } name)
            await db.Accounts.Where(a => a.Id == id).ExecuteUpdateAsync(set => set.SetProperty(a => a.DisplayName, name), cancelToken);
        await saveAsync(id, changes.Profile, cancelToken);
        await transaction.CommitAsync(cancelToken);
        return await users.ReadAsync(id, cancelToken);
    }

    private Task saveAsync(Guid accountId, TFields? fields, CancellationToken cancelToken) =>
        fields == null || profile == null ? Task.CompletedTask : profile.SaveAsync(accountId, fields, cancelToken);
}

/// <summary>Names the controller in the OpenAPI document, where the name of a generic type would look strange.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class ProfileNameAttribute : Attribute, IControllerModelConvention
{
    public void Apply(ControllerModel controller) => controller.ControllerName = "Profile";
}
