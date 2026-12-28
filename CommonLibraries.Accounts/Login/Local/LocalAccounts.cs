using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Accounts.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Login.Local;

/// <summary>Creates accounts with a password and lets them in. Each method returns the account that may sign in.</summary>
internal sealed class LocalAccounts(IAccountsDbContext db, AccountCreation creation, PasswordCheck passwords, AttemptLimits limits,
    IOptions<LoginSettings> login, IOptionsMonitor<LocalLoginSettings> registration, IAccountErrors errors)
{
    private bool isEnabled => login.Value.Local.Enabled;

    /// <summary>Creates the first administrator, which works once.</summary>
    public async Task<Guid> SetUpAsync(string userName, string? email, string password, CancellationToken cancelToken)
    {
        if (!isEnabled || await creation.IsSetupDoneAsync(cancelToken))
            throw errors.Create(AccountError.NotAllowed, "The setup is closed");
        return await creation.CreateAsync(new NewAccount(userName) { Email = email, PasswordHash = Passwords.Hash(password) },
            FirstAdministrator.Always, null, cancelToken);
    }

    /// <summary>Creates the account of a visitor.</summary>
    /// <param name="userName">The user name.</param>
    /// <param name="email">The email address, which nobody has confirmed yet.</param>
    /// <param name="password">The password.</param>
    /// <param name="saveFields">Saves the application's own fields, in the transaction of the account; null when there are none.</param>
    /// <param name="client">The client, from <see cref="ClientAddress"/>.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    public async Task<Guid> RegisterAsync(string userName, string email, string password, Func<Guid, Task>? saveFields, string? client,
        CancellationToken cancelToken)
    {
        if (!isEnabled || !registration.CurrentValue.AllowRegistration)
            throw errors.Create(AccountError.NotAllowed, "Visitors cannot register here");
        if (!await creation.IsSetupDoneAsync(cancelToken))
            throw errors.Create(AccountError.NotAllowed, "The setup is not done yet: there is no administrator");
        if (!await limits.TryRequestAsync(AccountAttemptKind.Registration, client, cancelToken))
            throw errors.Create(AccountError.TooManyRequests, "Too many requests from here. Try again later");
        return await creation.CreateAsync(new NewAccount(userName) { Email = email, PasswordHash = Passwords.Hash(password) },
            FirstAdministrator.Never, saveFields, cancelToken);
    }

    /// <summary>
    /// Checks a name and a password, and whether the account may sign in. Only somebody with the right password is told why not.
    /// </summary>
    public async Task<Guid> SignInAsync(string userName, string password, string? client, CancellationToken cancelToken)
    {
        if (!isEnabled)
            throw errors.Create(AccountError.NotAllowed, "This way to sign in is switched off");
        var account = await passwords.CheckAsync(userName, password, client);
        if (account.Disabled)
            throw errors.Create(AccountError.NotAllowed, "This account is disabled");
        // Administrators do not need it: after a typing error in the setup, nobody could sign in any more.
        if (login.Value.Local.RequireConfirmedEmail && account.ReservedEmailKey == null
            && !await db.AccountPermissions.AnyAsync(p => p.AccountId == account.Id && p.Permission == AppPermissions.SuperAdmin, cancelToken))
            throw errors.Create(AccountError.EmailNotConfirmed, "Confirm the email address first");
        return account.Id;
    }
}
