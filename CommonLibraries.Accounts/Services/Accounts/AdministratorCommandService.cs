using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class AdministratorCommandService(IAccountsDbContext db, IAccountTokenService tokens, IAccountEventService events,
    IOptions<LoginSettings> login, TimeProvider clock) : IAdministratorCommandService
{
    public async Task<MadeAdministrator> MakeAdministratorAsync(string userName, bool enable, CancellationToken cancelToken)
    {
        // Reading them checks them. A mistake in the settings should not come up after the change.
        var settings = login.Value;
        for (var tries = 1; ; tries++)
            try
            {
                return await makeAsync(userName, enable, settings, cancelToken);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation() && tries < 3)
            {
                // Somebody used the form for the first administrator at this moment. The next round sees that.
                db.ForgetChanges();
            }
    }

    private async Task<MadeAdministrator> makeAsync(string userName, bool enable, LoginSettings settings, CancellationToken cancelToken)
    {
        var key = ComparisonForm.Of(userName);
        var id = await db.Accounts.Where(a => a.UserNameKey == key).Select(a => (Guid?)a.Id).SingleOrDefaultAsync(cancelToken);
        await using var transaction = await db.BeginAsync(cancelToken);
        await db.LockAdministratorsAsync(clock, cancelToken);
        var account = (id == null ? null : await db.LockAccountAsync(id.Value, cancelToken))
            ?? throw new InvalidOperationException($"There is no account with the user name '{userName.Trim()}', so nothing was changed. The " +
                "user has to register or to sign in once before. The email address and the display name do not work here.");
        if (account.Disabled && !enable)
            throw new InvalidOperationException($"The account {account.UserName} is disabled, so nothing was changed. " +
                "Add --enable to enable it too.");

        if (!await db.AccountStates.AnyAsync(s => s.Name == AccountState.SetupDone, cancelToken))
            db.AccountStates.Add(new AccountState { Name = AccountState.SetupDone, Changed = clock.GetUtcNow().UtcDateTime });
        var wasAdministrator = await db.IsAdministratorAsync(account.Id, cancelToken);
        if (!wasAdministrator)
        {
            db.AccountPermissions.Add(new AccountPermission { AccountId = account.Id, Permission = AppPermissions.SuperAdmin });
            await tokens.EndHandedOverAsync(account.Id, cancelToken);
        }
        await db.SaveChangesAsync(cancelToken);
        if (account.Disabled)
        {
            await db.Accounts.Where(a => a.Id == account.Id).ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, false), cancelToken);
            await events.RaiseAsync(new AccountEvent(AccountEventKind.Enabled, account.Id), cancelToken);
        }
        if (!wasAdministrator)
            await events.RaiseAsync(new AccountEvent(AccountEventKind.MadeAdministrator, account.Id)
            {
                PermissionsAdded = [AppPermissions.SuperAdmin]
            }, cancelToken);
        await db.SaveChangesAsync(cancelToken);
        var linked = await db.AccountLogins.Where(l => l.AccountId == account.Id).Select(l => l.Provider).ToArrayAsync(cancelToken);
        await transaction.CommitAsync(cancelToken);
        return new MadeAdministrator(account.UserName, wasAdministrator, account.Disabled, switchedOff(account, linked, settings));
    }

    private static string? switchedOff(Account account, string[] linked, LoginSettings settings)
    {
        if ((account.PasswordHash != null && settings.Local.Enabled) || (account.Source == AccountSource.Directory && settings.Directory.Enabled)
            || settings.OAuthSettings.EnabledProviders.Any(p => linked.Contains(p.Name)))
            return null;
        return $"{LoginSettings.Section}:" + account.Source switch
        {
            AccountSource.Local => $"{nameof(LoginSettings.Local)}:{nameof(LocalLoginSettings.Enabled)}",
            AccountSource.Directory => $"{nameof(LoginSettings.Directory)}:{nameof(DirectoryLoginSettings.Enabled)}",
            _ => nameof(LoginSettings.OAuthSettings)
        };
    }
}
