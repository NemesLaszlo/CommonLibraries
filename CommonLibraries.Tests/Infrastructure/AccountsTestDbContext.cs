using CommonLibraries.Accounts;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Models.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Infrastructure;

public class AccountsTestDbContext(DbContextOptions<AccountsTestDbContext> options) : AppDbContext(options), IAccountsDbContext
{
    public DbSet<Member> Members => Set<Member>();

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<AccountLogin> AccountLogins => Set<AccountLogin>();

    public DbSet<AccountPermission> AccountPermissions => Set<AccountPermission>();

    public DbSet<AccountSession> AccountSessions => Set<AccountSession>();

    public DbSet<AccountToken> AccountTokens => Set<AccountToken>();

    public DbSet<AccountState> AccountStates => Set<AccountState>();

    public DbSet<AccountProtectionKey> AccountProtectionKeys => Set<AccountProtectionKey>();

    public DbSet<AccountAttempt> AccountAttempts => Set<AccountAttempt>();
}
