using CommonLibraries.Accounts.Database;
using CommonLibraries.Tests.Live;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CommonLibraries.Tests.Infrastructure;

public enum DatabaseEngine
{
    Sqlite,
    Postgres,
    SqlServer,
    MySql
}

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

    public DbSet<AccountRole> AccountRoles => Set<AccountRole>();

    public DbSet<AccountSession> AccountSessions => Set<AccountSession>();

    public DbSet<AccountToken> AccountTokens => Set<AccountToken>();

    public DbSet<AccountState> AccountStates => Set<AccountState>();

    public DbSet<AccountKey> AccountKeys => Set<AccountKey>();

    public DbSet<AccountAttempt> AccountAttempts => Set<AccountAttempt>();

    public static AccountsTestDbContext Open(DatabaseEngine engine, string connectionString)
    {
        var builder = new DbContextOptionsBuilder<AccountsTestDbContext>();
        Configure(builder, engine, connectionString);
        return new AccountsTestDbContext(builder.Options);
    }

    public static void Configure(DbContextOptionsBuilder builder, DatabaseEngine engine, string connectionString)
    {
        _ = engine switch
        {
            DatabaseEngine.Sqlite => builder.UseSqlite(connectionString),
            DatabaseEngine.Postgres => builder.UseNpgsql(connectionString),
            DatabaseEngine.SqlServer => builder.UseSqlServer(connectionString),
            _ => builder.UseMySql(connectionString, new MySqlServerVersion(new Version(9, 7)))
        };
        // The migration has no snapshot, because it serves every engine.
        builder.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
    }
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
        // Only the model is used, so nothing connects.
        using var db = AccountsTestDbContext.Open(engine, engine == DatabaseEngine.Sqlite ? "Data Source=:memory:" : "Server=unused");
        var model = db.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        migrationBuilder.Operations.AddRange(db.GetService<IMigrationsModelDiffer>().GetDifferences(null, model));
    }
}

/// <summary>A database of its own for one test, on any engine.</summary>
internal sealed class AccountsDatabase : IAsyncDisposable
{
    private readonly SqliteConnection? _keepAlive;

    public AccountsDatabase(DatabaseEngine engine = DatabaseEngine.Sqlite)
    {
        Engine = engine;
        var name = $"accounts_{Guid.NewGuid():N}";
        ConnectionString = engine switch
        {
            DatabaseEngine.Sqlite => $"Data Source={name};Mode=Memory;Cache=Shared",
            DatabaseEngine.Postgres => LiveTests.Postgres + name,
            DatabaseEngine.SqlServer => LiveTests.SqlServer + name,
            _ => LiveTests.MySql + name
        };
        if (engine != DatabaseEngine.Sqlite)
            return;
        _keepAlive = new SqliteConnection(ConnectionString);
        _keepAlive.Open();
    }

    public DatabaseEngine Engine { get; }

    public string ConnectionString { get; }

    public AccountsTestDbContext Open() => AccountsTestDbContext.Open(Engine, ConnectionString);

    public async Task<AccountsDatabase> MigrateAsync()
    {
        await using var db = Open();
        await db.Database.MigrateAsync();
        return this;
    }

    public async ValueTask DisposeAsync()
    {
        if (_keepAlive != null)
        {
            await _keepAlive.DisposeAsync();
            return;
        }
        await using var db = Open();
        await db.Database.EnsureDeletedAsync();
    }
}
