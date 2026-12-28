using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Local;

internal sealed class LocalAccountService(IAccountsDbContext db, IAccountCreationService creation, IPasswordCheckService passwords,
    IAttemptLimitService limits, IOptions<LoginSettings> login, IOptionsMonitor<LocalLoginSettings> registration, IAccountErrors errors)
    : ILocalAccountService
{
    private bool isEnabled => login.Value.Local.Enabled;

    public async Task<Guid> SetUpAsync(string userName, string? email, string password, CancellationToken cancelToken)
    {
        if (!isEnabled || await creation.IsSetupDoneAsync(cancelToken))
            throw errors.Create(AccountError.NotAllowed, "The setup is closed");
        return await creation.CreateAsync(new NewAccount(userName) { Email = email, PasswordHash = Passwords.Hash(password) },
            FirstAdministrator.Always, null, cancelToken);
    }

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
