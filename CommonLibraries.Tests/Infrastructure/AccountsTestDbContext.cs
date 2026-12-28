using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>A table of the application whose rows need an account.</summary>
public class Member : DbModel<Member>
{
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    public string City { get; set; } = "";

    protected override void OnModelCreating(EntityTypeBuilder<Member> builder) =>
        builder.HasOne<Account>().WithMany().HasForeignKey(m => m.AccountId).OnDelete(DeleteBehavior.Cascade);
}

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

/// <summary>Holds the operations that "dotnet ef migrations add" would write for the engine in use.</summary>
[DbContext(typeof(AccountsTestDbContext))]
[Migration("20260101000000_Accounts")]
public class AccountsMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var engine = ActiveProvider switch
        {
            "Microsoft.EntityFrameworkCore.Sqlite" => DatabaseEngine.Sqlite,
            "Npgsql.EntityFrameworkCore.PostgreSQL" => DatabaseEngine.Postgres,
            "Microsoft.EntityFrameworkCore.SqlServer" => DatabaseEngine.SqlServer,
            _ => DatabaseEngine.MySql
        };
        using var db = AccountsDatabase.ModelOnly(engine);
        var model = db.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        migrationBuilder.Operations.AddRange(db.GetService<IMigrationsModelDiffer>().GetDifferences(null, model));
    }
}

/// <summary>A database with the tables of the accounts.</summary>
internal sealed class AccountsDatabase(DatabaseEngine engine = DatabaseEngine.Sqlite) : IAsyncDisposable
{
    private readonly EngineDatabase _database = new(engine);

    /// <summary>For the model and its scripts. Nothing connects.</summary>
    public static AccountsTestDbContext ModelOnly(DatabaseEngine engine)
    {
        var builder = new DbContextOptionsBuilder<AccountsTestDbContext>();
        EngineDatabase.Configure(builder, engine, engine == DatabaseEngine.Sqlite ? "Data Source=:memory:" : "Server=unused");
        return new AccountsTestDbContext(builder.Options);
    }

    public void Configure(DbContextOptionsBuilder builder)
    {
        _database.Configure(builder);
        // The migration has no snapshot, because it serves every engine.
        builder.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
    }

    public AccountsTestDbContext Open()
    {
        var builder = new DbContextOptionsBuilder<AccountsTestDbContext>();
        Configure(builder);
        return new AccountsTestDbContext(builder.Options);
    }

    public async Task MigrateAsync()
    {
        await using var db = Open();
        await db.Database.MigrateAsync();
    }

    public async Task AddAsync(params object[] rows)
    {
        await using var db = Open();
        db.AddRange(rows);
        await db.SaveChangesAsync();
    }

    public async Task<Account> AddAccountAsync(string name = "ada", params string[] permissions)
    {
        var account = NewAccount(name);
        await AddAsync([account, .. permissions.Select(p => new AccountPermission { AccountId = account.Id, Permission = p })]);
        return account;
    }

    public static Account NewAccount(string name, string? emailKey = null, string? reservedEmailKey = null) => new()
    {
        Id = Guid.NewGuid(),
        UserName = name,
        UserNameKey = ComparisonForm.Of(name),
        DisplayName = name,
        EmailKey = emailKey,
        ReservedEmailKey = reservedEmailKey
    };

    public ValueTask DisposeAsync() => _database.DisposeAsync();
}
