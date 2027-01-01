using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>Lets people in whom a provider has identified, and links their login to an account that they have.</summary>
internal sealed class ProviderAccountService(IAccountsDbContext db, IExternalAccountService accounts, IAccountCreationService creation,
    IAccountEmailService emails, IAccountEventService events, IExternalSignInService signIn, DirectoryRecheck directory,
    IOptions<LoginSettings> login, TimeProvider clock) : IProviderAccountService
{
    public async Task<ProviderLoginError?> SignInAsync(HttpContext context, ProviderUser user)
    {
        var cancelToken = context.RequestAborted;
        var (id, error) = await findOrCreateAsync(user, cancelToken);
        if (id is not { } accountId || await signIn.BeginAsync(context, accountId, identityOf(user), login.Value.OAuthSettings.SessionDuration, cancelToken))
            return error;
        // The account has changed at this moment. The next round sees how.
        return await SignInAsync(context, user);
    }

    public async Task<ProviderLoginError?> LinkAsync(HttpContext context, ProviderUser user, Guid session)
    {
        var cancelToken = context.RequestAborted;
        var signedIn = (await context.AuthenticateAsync(SignedInUser.Scheme)).Principal;
        // Somebody else can have signed in to this browser in the meantime, and would get the login of the first one.
        if (SignedInUser.SessionOf(signedIn) != session || SignedInUser.AccountOf(signedIn) is not { } accountId)
            return ProviderLoginError.Expired;
        try
        {
            return await linkAsync(accountId, session, identityOf(user), cancelToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            // Another account has got the login at this moment. The next round sees that.
            db.ForgetChanges();
            return await linkAsync(accountId, session, identityOf(user), cancelToken);
        }
    }

    private async Task<ProviderLoginError?> linkAsync(Guid accountId, Guid session, ExternalIdentity identity, CancellationToken cancelToken)
    {
        await using var transaction = await db.BeginAsync(cancelToken);
        // What the cookie said can be some seconds old. When the owner has set a new password because of a stranger, the session of that
        // stranger has ended, and may not leave a login behind.
        var now = clock.GetUtcNow().UtcDateTime;
        if (await db.LockAccountAsync(accountId, cancelToken) is not { Disabled: false }
            || !await db.AccountSessions.AnyAsync(s => s.Id == session && s.Revoked == null && s.Ends > now, cancelToken))
            return ProviderLoginError.Expired;
        if (await accounts.FindAsync(identity, cancelToken) is { } owner)
            return owner.Id == accountId ? null : ProviderLoginError.LinkedToAnotherAccount;
        if (await db.AccountLogins.AnyAsync(l => l.AccountId == accountId && l.Provider == identity.Provider, cancelToken))
            return ProviderLoginError.AlreadyLinked;
        db.AccountLogins.Add(identity.LoginOf(accountId));
        await db.SaveChangesAsync(cancelToken);
        await events.RaiseAsync(new AccountEvent(AccountEventKind.LoginLinked, accountId) { ActorId = accountId, Provider = identity.Provider },
            cancelToken);
        await db.SaveChangesAsync(cancelToken);
        await transaction.CommitAsync(cancelToken);
        return null;
    }

    private static ExternalIdentity identityOf(ProviderUser user) => new(user.Provider, user.Issuer, user.Subject);

    private async Task<(Guid? Id, ProviderLoginError? Error)> findOrCreateAsync(ProviderUser user, CancellationToken cancelToken) =>
        await accounts.FindAsync(identityOf(user), cancelToken) is { } account
            ? await openAsync(account, cancelToken)
            : await createAsync(user, cancelToken);

    private async Task<(Guid? Id, ProviderLoginError? Error)> openAsync(Account account, CancellationToken cancelToken)
    {
        // With a linked login, somebody whom the company has let go could still come in.
        var gone = await directory.FindGoneAsync([(account.Id, account.Source, account.LastDirectoryCheck)], cancelToken);
        return account.Disabled || gone.Count > 0 ? (null, ProviderLoginError.AccountDisabled) : (account.Id, null);
    }

    private async Task<(Guid? Id, ProviderLoginError? Error)> createAsync(ProviderUser user, CancellationToken cancelToken)
    {
        var allowsNewUsers = login.Value.OAuthSettings.EnabledProviders.Single(p => p.Name == user.Provider).Settings.AllowNewUsers;
        var isSetupDone = await creation.IsSetupDoneAsync(cancelToken);
        if (isSetupDone && !allowsNewUsers)
            return (null, ProviderLoginError.NewUsersNotAllowed);
        // With local accounts, the form on the sign-in page makes the first administrator, and otherwise somebody of the directory when the
        // settings name one.
        if (!isSetupDone && (login.Value.Local.Enabled || login.Value.Directory.NamesAdministrators))
            return (null, ProviderLoginError.SetupNotDone);
        // Without both it is the first person who comes, also when new users are not allowed: otherwise nobody could ever begin.
        var first = isSetupDone ? FirstAdministrator.Never : allowsNewUsers ? FirstAdministrator.IfNone : FirstAdministrator.Always;

        var email = ExternalAccountService.EmailOf(user.Email);
        var isTaken = await isTakenAsync(user, email, cancelToken);
        try
        {
            var id = await accounts.CreateAsync(identityOf(user), new NewAccount(FreeUserName.Of(user.UserName))
            {
                Source = AccountSource.OAuth,
                DisplayName = ExternalAccountService.DisplayNameOf(user.DisplayName),
                Email = isTaken ? null : email
            }, first, user.IsEmailConfirmed, cancelToken);
            return (id, isTaken ? ProviderLoginError.EmailTaken : null);
        }
        catch (AppException)
        {
            // Somebody else was faster: became the first administrator, or confirmed the address. The next round sees that.
            db.ForgetChanges();
            if (await creation.IsSetupDoneAsync(cancelToken) != isSetupDone || await isTakenAsync(user, email, cancelToken) != isTaken)
                return await findOrCreateAsync(user, cancelToken);
            throw;
        }
    }

    /// <summary>
    /// True when the person has proved the address, and another account has it. For an address that is not proved it is false:
    /// strangers could find out who has an account here.
    /// </summary>
    private async Task<bool> isTakenAsync(ProviderUser user, string? email, CancellationToken cancelToken) =>
        user.IsEmailConfirmed && email != null && await emails.IsTakenAsync(ComparisonForm.Of(email), Guid.Empty, cancelToken);
}
