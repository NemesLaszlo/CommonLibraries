using CommonLibraries.Accounts;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Models.Sessions;
using CommonLibraries.Administration;
using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Administration.Models.Audit;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>The context of an application with accounts and the administration.</summary>
public class AdministrationTestDbContext(DbContextOptions<AdministrationTestDbContext> options)
    : AppDbContext(options), IAccountsDbContext, IAdministrationDbContext
{
    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<AccountLogin> AccountLogins => Set<AccountLogin>();

    public DbSet<AccountPermission> AccountPermissions => Set<AccountPermission>();

    public DbSet<AccountSession> AccountSessions => Set<AccountSession>();

    public DbSet<AccountToken> AccountTokens => Set<AccountToken>();

    public DbSet<AccountState> AccountStates => Set<AccountState>();

    public DbSet<AccountProtectionKey> AccountProtectionKeys => Set<AccountProtectionKey>();

    public DbSet<AccountAttempt> AccountAttempts => Set<AccountAttempt>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<ApiError> ApiErrors => Set<ApiError>();

    public DbSet<StoredSetting> StoredSettings => Set<StoredSetting>();
}
