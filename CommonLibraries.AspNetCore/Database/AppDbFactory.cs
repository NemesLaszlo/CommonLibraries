using CommonLibraries.AspNetCore.DatabaseCli;
using CommonLibraries.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.AspNetCore.Database;

/// <summary>
/// Creates the context of an application for the engine that the settings name. Each engine has a context of its own, derived from
/// <typeparamref name="TDb"/>, because the migrations differ. The application adds the engines, so it only references the providers it uses.
/// </summary>
/// <typeparam name="TDb">The context that the services of the application use.</typeparam>
public sealed class AppDbFactory<TDb> where TDb : AppDbContext
{
    private const string Section = "ConnectionStrings";
    private const string TypeSetting = $"{Section}:InternalDbType";
    private const string ConnectionSetting = $"{Section}:InternalDb";
    private const string SchemaSetting = $"{Section}:Schema";
    private const string MySqlVersionSetting = $"{Section}:MySqlServerVersion";

    private const string DefaultSqliteConnection = "Data Source=database.db";

    private readonly Dictionary<InternalDbType, IEngine> _engines = [];

    /// <summary>Adds an engine that the application can use.</summary>
    /// <typeparam name="TEngineDb">The context with the migrations. Its constructor takes its <c>DbContextOptions</c> only.</typeparam>
    /// <param name="type">The engine.</param>
    /// <param name="useEngine">Calls <c>UseNpgsql</c> or its like. The schema of the settings is added afterwards.</param>
    public AppDbFactory<TDb> AddEngine<TEngineDb>(InternalDbType type, Action<DbContextOptionsBuilder, DatabaseConnection> useEngine)
        where TEngineDb : TDb
    {
        _engines.Add(type, new Engine<TEngineDb>(useEngine));
        return this;
    }

    /// <summary>A context outside the services of the application, for tools and tests.</summary>
    /// <exception cref="NotSupportedException">The application has no such engine.</exception>
    public TDb Create(DatabaseConnection database) => engineOf(database.Type).Create(database);

    /// <summary>A context for a command, to pass to <c>AddDatabaseCliOptions</c>.</summary>
    /// <param name="asked">What the command line names. Null values mean the database of the settings.</param>
    /// <param name="services">The services of the application, with those of <c>AddDatabase</c>.</param>
    public AppDbContext CreateForCommand(DbInfo<InternalDbType> asked, IServiceProvider services)
    {
        var own = services.GetRequiredService<DatabaseConnection>();
        if (asked.ConnectionString != null)
            return Create(own with { Type = asked.Type ?? own.Type, ConnectionString = asked.ConnectionString, Schema = asked.Schema });

        if (asked.Type != null && asked.Type != own.Type)
            throw new InvalidOperationException(
                $"The settings name a database of the type {own.Type}. Give a connection string for {asked.Type} too.");
        return Create(own with { Schema = asked.Schema ?? own.Schema });
    }

    /// <summary>
    /// Reads the section <c>ConnectionStrings</c>. What is wrong with it is in the problems of the reader. Nothing connects to the database.
    /// </summary>
    public DatabaseConnection ReadSettings(SettingsReader settings)
    {
        var problemsBefore = settings.Problems.Count;
        var type = settings.ReadChoice<InternalDbType>(TypeSetting);
        var fallback = type == InternalDbType.Sqlite ? DefaultSqliteConnection : "";
        var database = new DatabaseConnection(type, settings.ReadText(ConnectionSetting) ?? fallback, settings.ReadText(SchemaSetting),
            settings.ReadText(MySqlVersionSetting));

        // Without a valid type, nobody can tell what is wrong with the others.
        if (settings.Problems.Count == problemsBefore)
            check(database, settings);
        return database;
    }

    /// <summary>Takes the server and the name out of the connection string, without connecting.</summary>
    public DatabaseInfo Describe(DatabaseConnection database)
    {
        using var db = Create(database);
        var connection = db.Database.GetDbConnection();
        // SQLite has one database in a file and calls it "main".
        var name = database.Type == InternalDbType.Sqlite ? "" : connection.Database;
        return new DatabaseInfo(database.Type, connection.DataSource, name);
    }

    internal void Register(IServiceCollection services, DatabaseConnection database) => engineOf(database.Type).Register(services, database);

    private void check(DatabaseConnection database, SettingsReader settings)
    {
        var because = $"{TypeSetting} is \"{database.Type}\"";
        if (!_engines.ContainsKey(database.Type))
        {
            settings.AddProblem($"{because}, but this application can only use {string.Join(", ", _engines.Keys)}.");
            return;
        }

        var hasSchemas = database.Type is InternalDbType.Postgres or InternalDbType.MsSql;
        if (!hasSchemas && database.Schema != null)
            settings.AddProblem($"{because}, which has no schemas, but {SchemaSetting} is set.");

        var hasWrongVersion = database.MySqlServerVersion != null && !Version.TryParse(database.MySqlServerVersion, out _);
        if (hasWrongVersion)
            settings.AddProblem($"{MySqlVersionSetting} has to be a version, such as 8.4.0.");

        if (database.ConnectionString.Length == 0)
            settings.Require(because, ConnectionSetting);
        else if (!hasWrongVersion)
            checkConnectionString(database, because, settings);
    }

    private void checkConnectionString(DatabaseConnection database, string because, SettingsReader settings)
    {
        try
        {
            var info = Describe(database);
            // Settings often ship with a file of SQLite. The other engines would take its name for a server, and look for that a long time.
            var isFile = info.Name.Length == 0 && info.Server.EndsWith(".db", StringComparison.OrdinalIgnoreCase);
            if (isFile && database.Type != InternalDbType.Sqlite)
                settings.AddProblem($"{because}, but {ConnectionSetting} still names a file of SQLite.");
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            // Without the message of the exception, which can have the part of a password that follows a semicolon.
            settings.AddProblem($"{because}, but {ConnectionSetting} is no connection string for it. "
                + "A password with a semicolon or an equals sign needs quotes around it.");
        }
    }

    private IEngine engineOf(InternalDbType type) =>
        _engines.TryGetValue(type, out var engine) ? engine : throw new NotSupportedException($"This application has no context for {type}.");

    private interface IEngine
    {
        TDb Create(DatabaseConnection database);

        void Register(IServiceCollection services, DatabaseConnection database);
    }

    private sealed class Engine<TEngineDb>(Action<DbContextOptionsBuilder, DatabaseConnection> useEngine) : IEngine where TEngineDb : TDb
    {
        public TDb Create(DatabaseConnection database)
        {
            var options = new DbContextOptionsBuilder<TEngineDb>();
            configure(options, database);
            return (TDb)Activator.CreateInstance(typeof(TEngineDb), options.Options)!;
        }

        public void Register(IServiceCollection services, DatabaseConnection database) =>
            services.AddDbContext<TDb, TEngineDb>(options => configure(options, database));

        private void configure(DbContextOptionsBuilder options, DatabaseConnection database)
        {
            // A unique index that refuses the second of two equal rows is often part of the plan, not an error for the log. Everything else
            // arrives as an exception, which whoever handles it logs. This comes first, so that the application can choose other levels.
            options.ConfigureWarnings(warnings => warnings.Log(
                (RelationalEventId.CommandError, LogLevel.Debug), (RelationalEventId.ConnectionError, LogLevel.Debug),
                (CoreEventId.SaveChangesFailed, LogLevel.Debug)));

            useEngine(options, database);

            // After the engine, because it moves the table with the applied migrations too.
            options.UseSchema(database.Schema);
        }
    }
}
