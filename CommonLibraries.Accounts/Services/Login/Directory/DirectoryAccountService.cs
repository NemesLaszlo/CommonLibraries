using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Directory;

internal sealed class DirectoryAccountService(IAccountsDbContext db, IDirectoryService directory, IAttemptLimitService limits,
    IExternalAccountService accounts, IAccountCreationService creation, IAccountEmailService emails, IGivenPermissionService permissions,
    IExternalSignInService signIn, IAccountEventService events, IOptions<LoginSettings> login, IAccountErrors errors, TimeProvider clock)
    : IDirectoryAccountService
{
    public async Task<Guid> SignInAsync(HttpContext context, string userName, string password)
    {
        if (!login.Value.Directory.Enabled)
            throw errors.Create(AccountError.NotAllowed, "This way to sign in is switched off");
        var cancelToken = CancellationToken.None;
        var client = ClientAddress.HashOf(context);
        if (await limits.BeginLoginAsync(AccountAttemptKind.DirectoryLogin, ComparisonForm.Of(userName), client, cancelToken) is not { } attempt)
            throw wrongPassword();
        var result = await directory.SignInAsync(userName, password, cancelToken);
        if (result.Answer == DirectoryAnswer.NoAnswer)
        {
            // Otherwise people who try while the directory is away would have to wait when it is back.
            if (!result.MayHavePassword)
                await limits.TakeBackAsync(attempt, cancelToken);
            throw errors.Create(AccountError.DirectoryUnavailable, "The directory does not answer now. Try again later, or sign in another way");
        }
        if (!result.IsFound)
        {
            await tellWhenBlockedAsync(attempt, result.PersonId, cancelToken);
            throw wrongPassword();
        }

        await limits.SucceedAsync(attempt, cancelToken);
        var id = await accountOfAsync(result.User, cancelToken);
        return await signIn.BeginAsync(context, id, ExternalIdentity.OfDirectory(result.User.Id), limit: null, cancelToken) ? id : throw disabled();
    }

    private async Task<Guid> accountOfAsync(DirectoryUser user, CancellationToken cancelToken)
    {
        var identity = ExternalIdentity.OfDirectory(user.Id);
        var email = ExternalAccountService.EmailOf(user.Email);
        var account = await accounts.FindAsync(identity, cancelToken);
        if (account?.Disabled == true)
            throw disabled();
        var id = account?.Id ?? await accounts.CreateAsync(identity, new NewAccount(FreeUserName.Of(user.UserName))
        {
            Source = AccountSource.Directory,
            DisplayName = ExternalAccountService.DisplayNameOf(user.DisplayName),
            Email = email,
            Permissions = user.Permissions
        }, await firstAdministratorAsync(user, cancelToken), isEmailConfirmed: false, cancelToken);

        // These people cannot change the address here, so it follows the directory. The names stay: others know them by these.
        if (account != null && email != null && ComparisonForm.Of(email) != account.EmailKey)
            await emails.ChangeAsync(id, email, cancelToken);
        await permissions.UpdateAsync(id, user.Permissions, cancelToken);
        var now = clock.GetUtcNow().UtcDateTime;
        await db.Accounts.Where(a => a.Id == id).ExecuteUpdateAsync(set => set.SetProperty(a => a.LastDirectoryCheck, now), cancelToken);
        return id;
    }

    /// <summary>
    /// While there is no administrator, those whom the settings or a group make one can sign in, and that ends the setup. Others
    /// cannot: the first of them would become the administrator. That is right only when nothing else could ever make one.
    /// </summary>
    private async Task<FirstAdministrator> firstAdministratorAsync(DirectoryUser user, CancellationToken cancelToken)
    {
        if (user.Permissions.Any(p => p.Permission == AppPermissions.SuperAdmin))
            return FirstAdministrator.IfNone;
        if (await creation.IsSetupDoneAsync(cancelToken))
            return FirstAdministrator.Never;
        var settings = login.Value;
        if (settings.Local.Enabled || settings.Directory.FilledAdminUsers.Any() || settings.Directory.GroupsOf(AppPermissions.SuperAdmin).Any())
            throw errors.Create(AccountError.NotAllowed, "The setup is not done yet: there is no administrator");
        return FirstAdministrator.IfNone;
    }

    private async Task tellWhenBlockedAsync(AccountAttempt attempt, string? personId, CancellationToken cancelToken)
    {
        if (personId != null && await limits.ReachedLimitAsync(attempt, cancelToken)
            && await accounts.FindAsync(ExternalIdentity.OfDirectory(personId), cancelToken) is { } account)
            await events.RaiseAloneAsync(new AccountEvent(AccountEventKind.SignInBlocked, account.Id), cancelToken);
    }

    private AppException disabled() => errors.Create(AccountError.NotAllowed, "This account is disabled");

    private AppException wrongPassword() => errors.Create(AccountError.WrongPassword, "The user name or the password is not right");
}
