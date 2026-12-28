using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>A database with the tables of the accounts.</summary>
internal sealed class AccountsDatabase(DatabaseEngine engine = DatabaseEngine.Sqlite, bool inFile = false) : IAsyncDisposable
{
    private readonly EngineDatabase _database = new(engine, inFile);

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
        ReservedEmailKey = reservedEmailKey,
        Created = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc)
    };

    public ValueTask DisposeAsync() => _database.DisposeAsync();
}
