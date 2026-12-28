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
