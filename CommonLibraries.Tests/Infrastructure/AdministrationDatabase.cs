using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>A database with the tables of the accounts and the administration.</summary>
internal sealed class AdministrationDatabase(DatabaseEngine engine = DatabaseEngine.Sqlite, bool inFile = false) : IAsyncDisposable
{
    private readonly EngineDatabase _database = new(engine, inFile);

    /// <summary>For the model and its scripts. Nothing connects.</summary>
    public static AdministrationTestDbContext ModelOnly(DatabaseEngine engine)
    {
        var builder = new DbContextOptionsBuilder<AdministrationTestDbContext>();
        EngineDatabase.Configure(builder, engine, engine == DatabaseEngine.Sqlite ? "Data Source=:memory:" : "Server=unused");
        return new AdministrationTestDbContext(builder.Options);
    }

    public void Configure(DbContextOptionsBuilder builder)
    {
        _database.Configure(builder);
        // The migration has no snapshot, because it serves every engine.
        builder.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
    }

    public AdministrationTestDbContext Open()
    {
        var builder = new DbContextOptionsBuilder<AdministrationTestDbContext>();
        Configure(builder);
        return new AdministrationTestDbContext(builder.Options);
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

    /// <summary>Adds an account that holds these permissions.</summary>
    public async Task<Account> AddAccountAsync(string name, params string[] permissions)
    {
        var account = AccountsDatabase.NewAccount(name);
        await AddAsync([account, .. permissions.Select(p => new AccountPermission { AccountId = account.Id, Permission = p })]);
        return account;
    }

    public ValueTask DisposeAsync() => _database.DisposeAsync();
}
