# Database

## A context whose entities configure themselves

```csharp
using CommonLibraries;

public class Book : DbModel<Book>
{
    public int Id { get; set; }

    public string Isbn { get; set; } = "";

    protected override void OnModelCreating(EntityTypeBuilder<Book> builder) => builder.HasIndex(b => b.Isbn).IsUnique();
}

public class StoreDbContext(DbContextOptions<StoreDbContext> options) : AppDbContext(options)
{
    public DbSet<Book> Books => Set<Book>();
}
```

`AppDbContext` calls the configuration of every entity that derives from `DbModel`. If you override `OnModelCreating`, call
the base method last, when your entities are in the model. For services that should not depend on the context itself, add
the interface `IDbContext` to your context.

## A schema chosen by the installation

```csharp
options.UseNpgsql(connectionString).UseSchema(configuration["Database:Schema"]);
```

Create the migrations without a schema. When they run, every table, index and key goes into the schema of `UseSchema`,
which the first migration creates, and so does the table with the applied migrations. Two installations can then share a
database. Call `UseSchema` after `UseNpgsql` or `UseSqlServer`. A table that a migration puts into a schema of its own stays
there.

A migration with SQL of its own can ask for the schema:

```csharp
using CommonLibraries.Core.Database.Schema;

public partial class AddView(IDbContextSchema schema) : Migration
```

`schema.Schema` is null when none is set. The context must then always call `UseSchema`, also when the setting is empty.

## An engine chosen by the installation

An application that runs on a small machine and in a data center can leave the choice to the installation:

```json
"ConnectionStrings": {
  "InternalDbType": "Postgres",
  "InternalDb": "Host=localhost;Database=store;Username=store;Password=...",
  "Schema": "",
  "MySqlServerVersion": ""
}
```

| Setting | Meaning |
|---|---|
| `InternalDbType` | `Sqlite`, `MsSql`, `Postgres` or `MySql`. `Sqlite` by default |
| `InternalDb` | The connection string. For SQLite, `Data Source=database.db` by default. A relative path starts at the working folder |
| `Schema` | The schema of the tables, for PostgreSQL and SQL Server. The default one when it is empty |
| `MySqlServerVersion` | The version of the MySQL server, such as `8.4.0`, for `UseMySql` |

The migrations differ between the engines, so each one has a context of its own. The rest of the application uses the base class.
The application adds the engines it supports, with the providers it references:

```csharp
using CommonLibraries.AspNetCore.Database;

public abstract class StoreDbContext(DbContextOptions options) : AppDbContext(options)
{
    public static readonly AppDbFactory<StoreDbContext> Factory = new AppDbFactory<StoreDbContext>()
        .AddEngine<SqliteStoreDb>(InternalDbType.Sqlite, (options, database) => options.UseSqlite(database.ConnectionString))
        .AddEngine<PostgresStoreDb>(InternalDbType.Postgres, (options, database) => options.UseNpgsql(database.ConnectionString));
}

public class SqliteStoreDb(DbContextOptions<SqliteStoreDb> options) : StoreDbContext(options);

public class PostgresStoreDb(DbContextOptions<PostgresStoreDb> options) : StoreDbContext(options);
```

```csharp
var database = builder.Services.Common().AddDatabase(builder.Configuration, StoreDbContext.Factory);
// ... build the application ...
app.Logger.LogInformation("Database: {Type} {Server} {Name}", database.Type, database.Server, database.Name);
await app.Common().MigrateDatabaseAsync<StoreDbContext>();
```

- Wrong settings stop `AddDatabase` with a message that names all of them. An application that
  [checks its settings](settings.md#find-every-mistake-at-once) before that calls `Factory.ReadSettings(settings)`.
- `MigrateDatabaseAsync` migrates as described below, and fails at once when the server is away.
- `Factory.Create(new DatabaseConnection(...))` makes a context for tests and for `IDesignTimeDbContextFactory`.
- `Factory.CreateForCommand` is the function for [the commands](#commands):
  `options.AddDatabaseCliOptions<InternalDbType>(StoreDbContext.Factory.CreateForCommand)`.
- EF Core logs every failed statement as an error, also one that the application expects. The factory lowers these lines to `Debug`,
  because the same error arrives as an exception. `ConfigureWarnings` in `AddEngine` can choose another level.

## Times in UTC

PostgreSQL takes only times in UTC, and the other engines forget the zone. With this in the context, every `DateTime` is stored and
read in UTC:

```csharp
using CommonLibraries.Core.Database;

protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
    configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();
```

A time without a zone counts as UTC. Times are cut to microseconds, which all engines keep.

## Changes at the same moment

```csharp
await using var transaction = await db.BeginAsync(cancelToken);
// ... lock a row, read, change ...
await transaction.CommitAsync(cancelToken);
```

`BeginAsync` begins a transaction in which each statement sees what others have committed by then. MySQL alone would go on with the
rows as they were at the first read, also after it waited for a lock.

For a row of which there can be only one, let the database decide, and ask what became of it:

```csharp
db.Brands.Add(new Brand { Name = name }); // with a unique index on the name
if (!await db.TrySaveUniqueAsync(cancelToken))
    throw new AppException<ErrorCode>(ErrorCode.NameTaken, "There is a brand with this name.", 409);
```

It repeats the attempt after a deadlock. Call it outside a transaction. Both methods are for a context with the interface `IDbContext`.

## Migrations when several servers start

```csharp
await db.Database.MigrateWithLockAsync(logger);
```

The first server takes a lock and migrates. The others wait and then find nothing to do. The lock
belongs to a connection, so it is free again when a server dies.

| Database | Lock |
|---|---|
| PostgreSQL | An advisory lock of a transaction, which also works behind PgBouncer |
| SQL Server | An application lock of the session |
| MySQL, MariaDB | A named lock |
| SQLite | None: the file belongs to one server. A lock that EF Core left behind after a crash is removed |

The lock is taken in the maintenance database of the server, or in the application's own one when the account may not
connect there. If neither works, or the lock is not free after 10 minutes, the migration runs without it and a warning is
logged. The lock opens a connection of its own, so it needs the password in the connection string: with an
`NpgsqlDataSource`, set `Persist Security Info=true`.

## Commands

```csharp
using CommonLibraries.AspNetCore.Cli;

var command = CliHelper.Parse(args, options => options.AddDatabaseCliOptions<DbType>((database, services) =>
    CreateContext(database.Type ?? DbType.Postgres, database.ConnectionString ?? ownConnectionString, database.Schema)));
if (command.Result == CliParseResultType.CliError)
    return 1;
// ... build the application ...
if (command.CliAction != null)
    return await command.CliAction(app.Services);
```

`DbType` is an enum of yours with the engines you support. The function gets null values when the command is about the
application's own database.

| Command | What it does |
|---|---|
| `app database migrations list` | Lists the migrations and tells which are applied |
| `app database migrations migrate --name X` | Migrates to the latest version, or forward or back to X |
| `app database migrations script` | Prints the SQL, for databases that the application may not change |
| `app database copy --to-db-type SqlServer --to-db-connection-string "..."` | Copies all data to another database, also of another engine |
| `app database clear` | Deletes all rows |
| `app database populate --record-count 10000` | Fills the tables with random data; migrate a new database first |

`copy` and `clear` delete data, so they need `--accept-data-loss`. When a database that is in use has to change its version
first, they need `--perform-migration` too; `copy` brings the source back to its old version afterwards.

`copy` checks before it deletes anything, and refuses what it could not copy completely:

- join tables without a class, and properties that exist only in the model
- keys that SQL Server, as the target, makes itself (`IDENTITY`)
- rows without a value, 0 or null, where the target would put its default
- a default value inside an owned type or a complex property
- tables that refer to themselves, when the reference is required, the table has a row version, or the target is MySQL;
  `clear` refuses them on MySQL too
- tables that refer to each other in a circle
- a target that is the source itself, also under another name of the server

After a copy to PostgreSQL, the sequences continue after the highest copied number.

`app help` and `app database help` list the commands, `app database copy --help` the options of one. Commands of your
own derive from `CliActionHandler<TVerb>` and are added with `RegisterRootHandler`. They use [CommandLineParser](https://github.com/commandlineparser/commandline).

## Random data in code

```csharp
await db.Populate(recordsPerTable: 10_000, uniqueRecords: 500, logger);
```

Tables are filled in the order of their references. Keys and unique columns are different for each row, references are
picked at random, and the other values are used again after 500 rows, which keeps it fast. It works with any `DbContext` through
`PopulateWithRandomData`.

Random values know nothing of check constraints. For columns that one compares or limits, the entity gives values of its own,
next to the constraint. Here the total of an order is a sum:

```csharp
builder.ToTable(t => t.HasCheckConstraint("CK_Orders_Total", "Total > 0 AND Total = Subtotal + DeliveryPrice"));
builder.CorrectInPopulate(order =>
{
    order.Subtotal = Math.Max(order.Subtotal, 1);
    order.Total = order.Subtotal + order.DeliveryPrice;
});
```

It changes each random row before it is saved. Keys, references and unique columns have to stay as they are. A table for
which random rows make no sense, such as one of keys, stays empty with `builder.LeaveOutOfPopulate()`.
