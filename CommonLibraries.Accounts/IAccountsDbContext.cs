using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Models.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts;

/// <summary>
/// Implemented by the application's context, so accounts are stored in its database. The application adds the migration. It may read the
/// tables, for example <see cref="Account.Created"/> and <see cref="AccountLogins"/> for a download of one's own data. Changes go through
/// the services, which also end sessions and raise the <see cref="Services.Accounts.AccountEvent"/>.
/// </summary>
public interface IAccountsDbContext : IDbContext
{
    /// <summary>The users.</summary>
    DbSet<Account> Accounts { get; }

    /// <summary>Who the users are in a directory or at a provider.</summary>
    DbSet<AccountLogin> AccountLogins { get; }

    /// <summary>The permissions that were given to the users.</summary>
    DbSet<AccountPermission> AccountPermissions { get; }

    /// <summary>Who is signed in.</summary>
    DbSet<AccountSession> AccountSessions { get; }

    /// <summary>The tokens of links that work once.</summary>
    DbSet<AccountToken> AccountTokens { get; }

    /// <summary>Facts about all accounts together.</summary>
    DbSet<AccountState> AccountStates { get; }

    /// <summary>The keys that protect cookies.</summary>
    DbSet<AccountProtectionKey> AccountProtectionKeys { get; }

    /// <summary>What counts for the limits.</summary>
    DbSet<AccountAttempt> AccountAttempts { get; }
}
