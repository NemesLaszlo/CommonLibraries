using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Directory;

internal sealed class DirectoryAccountService(IDirectoryService directory, IAttemptLimitService limits, LoginRefusal refusal,
    IExternalAccountService accounts, IAccountCreationService creation, IDirectoryUpdateService updates, IExternalSignInService signIn,
    IAccountEventService events, IOptions<LoginSettings> login, IAccountErrors errors) : IDirectoryAccountService
{
    public async Task<Guid> SignInAsync(HttpContext context, string userName, string password)
    {
        if (!login.Value.Directory.Enabled)
            throw errors.Create(AccountError.NotAllowed, "This way to sign in is switched off");
        var begun = refusal.Begin();
        var user = await findAsync(userName, password, ClientAddress.HashOf(context));
        if (user == null)
        {
            await refusal.WaitAsync(begun);
            throw errors.WrongPassword();
        }

        var (id, error) = await BeginAsync(context, user, CancellationToken.None);
        return id ?? throw errors.Create(AccountError.NotAllowed, error == ProviderLoginError.SetupNotDone
            ? "The setup is not done yet: there is no administrator"
            : "This account is disabled");
    }

    public async Task<(Guid? Id, ProviderLoginError? Error)> BeginAsync(HttpContext context, DirectoryUser user, CancellationToken cancelToken)
    {
        var (id, error) = await accountOfAsync(user, cancelToken);
        if (id is not { } accountId)
            return (null, error);
        return await signIn.BeginAsync(context, accountId, ExternalIdentity.OfDirectory(user.Id), limit: null, cancelToken)
            ? (accountId, null)
            : (null, ProviderLoginError.AccountDisabled);
    }

    /// <summary>The person with this name and password. Null when the directory refuses them, or when the client has to wait.</summary>
    private async Task<DirectoryUser?> findAsync(string userName, string password, string? client)
    {
        // Not cancelled with the request: an attempt counts also when nobody waits for its answer.
        var cancelToken = CancellationToken.None;
        var attempt = await limits.BeginLoginAsync(AccountAttemptKind.DirectoryLogin, ComparisonForm.Of(userName), client, cancelToken);
        if (attempt == null)
            return null;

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
            return null;
        }

        await limits.SucceedAsync(attempt, cancelToken);
        return result.User;
    }

    private async Task<(Guid? Id, ProviderLoginError? Error)> accountOfAsync(DirectoryUser user, CancellationToken cancelToken)
    {
        var identity = ExternalIdentity.OfDirectory(user.Id);
        var account = await accounts.FindAsync(identity, cancelToken);
        if (account?.Disabled == true)
            return (null, ProviderLoginError.AccountDisabled);
        FirstAdministrator? first = account == null ? await firstAdministratorAsync(user, cancelToken) : FirstAdministrator.Never;
        if (first == null)
            return (null, ProviderLoginError.SetupNotDone);
        var id = account?.Id ?? await accounts.CreateAsync(identity, new NewAccount(FreeUserName.Of(user.UserName))
        {
            Source = AccountSource.Directory,
            DisplayName = ExternalAccountService.DisplayNameOf(user.DisplayName),
            Permissions = user.Permissions
        }, first.Value, isEmailConfirmed: false, cancelToken);

        // A new account gets its address here too. The names stay as they are: others know the person by these.
        await updates.UpdateAsync(id, user, cancelToken);
        return (id, null);
    }

    /// <summary>
    /// While there is no administrator, those whom the settings or a group make one can sign in, and that ends the setup. Others
    /// cannot, and the result is null: the first of them would become the administrator. That is right only when nothing else could ever
    /// make one.
    /// </summary>
    private async Task<FirstAdministrator?> firstAdministratorAsync(DirectoryUser user, CancellationToken cancelToken)
    {
        if (user.Permissions.Any(p => p.Permission == AppPermissions.SuperAdmin))
            return FirstAdministrator.IfNone;
        if (await creation.IsSetupDoneAsync(cancelToken))
            return FirstAdministrator.Never;
        var settings = login.Value;
        return settings.Local.Enabled || settings.Directory.NamesAdministrators ? null : FirstAdministrator.IfNone;
    }

    private async Task tellWhenBlockedAsync(AccountAttempt attempt, string? personId, CancellationToken cancelToken)
    {
        var isBlocked = await limits.ReachedLimitAsync(attempt, cancelToken);
        if (!isBlocked || personId == null)
            return;
        var account = await accounts.FindAsync(ExternalIdentity.OfDirectory(personId), cancelToken);
        if (account != null)
            await events.RaiseAloneAsync(new AccountEvent(AccountEventKind.SignInBlocked, account.Id), cancelToken);
    }
}
