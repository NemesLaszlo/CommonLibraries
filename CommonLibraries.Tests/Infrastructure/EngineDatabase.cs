using System.Diagnostics;
using CommonLibraries.Tests.Live;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Infrastructure;

public enum DatabaseEngine
{
    Sqlite,
    Postgres,
    SqlServer,
    MySql
}

/// <summary>
/// A database of its own for one test. SQLite is in memory or in a file; the others are on the servers of the live tests. All are deleted.
/// </summary>
internal sealed class EngineDatabase : IAsyncDisposable
{
    private readonly SqliteConnection? _keepAlive;
    private readonly string? _file;

    /// <param name="engine">The engine.</param>
    /// <param name="inFile">
    /// For SQLite: in a file, others can read while somebody writes, and see what was there before, as with most other engines. In memory
    /// they wait.
    /// </param>
    public EngineDatabase(DatabaseEngine engine, bool inFile = false)
    {
        Engine = engine;
        var name = $"test_{Guid.NewGuid():N}";
        if (engine == DatabaseEngine.Sqlite && inFile)
        {
            _file = Path.Combine(Path.GetTempPath(), $"{name}.db");
            ConnectionString = $"Data Source={_file}";
            return;
        }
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

    /// <summary>For the start of a fixture with several engines.</summary>
    public static void NeedServer(DatabaseEngine engine)
    {
        if (engine != DatabaseEngine.Sqlite)
            LiveTests.NeedServers();
    }

    public void Configure(DbContextOptionsBuilder builder) => Configure(builder, Engine, ConnectionString);

    public static void Configure(DbContextOptionsBuilder builder, DatabaseEngine engine, string connectionString) => _ = engine switch
    {
        DatabaseEngine.Sqlite => builder.UseSqlite(connectionString),
        DatabaseEngine.Postgres => builder.UseNpgsql(connectionString),
        DatabaseEngine.SqlServer => builder.UseSqlServer(connectionString),
        _ => builder.UseMySql(connectionString, new MySqlServerVersion(new Version(9, 7)))
    };

    public async ValueTask DisposeAsync()
    {
        if (_file != null)
        {
            await deleteAsync(_file);
            return;
        }
        if (_keepAlive != null)
        {
            await _keepAlive.DisposeAsync();
            return;
        }
        var builder = new DbContextOptionsBuilder();
        Configure(builder);
        await using var db = new DbContext(builder.Options);
        await db.Database.EnsureDeletedAsync();
    }

    /// <summary>
    /// Deletes the file of a database. A job or the end of a request can still have a connection for a moment after its application is gone.
    /// One that nobody closes fails the test after 10 seconds.
    /// </summary>
    private async Task deleteAsync(string file)
    {
        var watch = Stopwatch.StartNew();
        while (File.Exists(file))
        {
            try
            {
                using var connection = new SqliteConnection(ConnectionString);
                SqliteConnection.ClearPool(connection);
                File.Delete(file);
            }
            catch (IOException) when (watch.Elapsed < TimeSpan.FromSeconds(10))
            {
                await Task.Delay(50);
            }
        }
    }
}
