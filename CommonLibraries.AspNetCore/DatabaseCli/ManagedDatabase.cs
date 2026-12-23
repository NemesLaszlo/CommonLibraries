using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.AspNetCore.DatabaseCli;

/// <summary>A database that a command updates, clears or copies.</summary>
internal sealed class ManagedDatabase(AppDbContext context, string name, ILogger log) : IAsyncDisposable
{
    private const int PageSize = 1000;
    private const string SqlServer = "Microsoft.EntityFrameworkCore.SqlServer";
    private const string Postgres = "Npgsql.EntityFrameworkCore.PostgreSQL";
    private const string Sqlite = "Microsoft.EntityFrameworkCore.Sqlite";

    private readonly AppDbContext _context = context;

    private string? _originalMigration;

    private string Provider => _context.Database.ProviderName ?? "";

    private bool IsMySql => Provider.Contains("MySql", StringComparison.Ordinal);

    // One entry for each inheritance tree: a query for the root returns the derived entities too.
    private IEnumerable<IEntityType> Tables => _context.Model.GetRootsInOrderOfSafeCreation().Where(e => !e.HasSharedClrType);

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    /// <summary>True when both are the same tables, however their connection strings are written.</summary>
    public async Task<bool> IsSameAsync(ManagedDatabase other) =>
        Provider == other.Provider && await locationAsync() == await other.locationAsync();

    public async Task UpdateAsync(IAcceptMigration consent)
    {
        var known = _context.Database.GetMigrations().ToArray();
        var applied = (await _context.Database.GetAppliedMigrationsAsync()).ToArray();
        if (applied.Except(known).Any())
            throw new InvalidOperationException($"A newer version of the application uses {name}. Update this one first.");
        var pending = known.Except(applied).Count();
        if (pending == 0)
            return;
        if (applied.Length > 0 && !consent.AcceptMigration)
            throw new InvalidOperationException($"{pending} migrations have to be applied to {name} first. In rare cases this loses " +
                "data. Pass --perform-migration to accept it.");
        log.LogInformation("Applying {Count} migrations to {Database}", pending, name);
        await _context.Database.MigrateWithLockAsync(log);
        _originalMigration = applied.LastOrDefault();
    }

    /// <summary>Takes back what <see cref="UpdateAsync"/> applied, so the application that uses the database still works.</summary>
    public async Task RestoreVersionAsync()
    {
        if (_originalMigration == null)
            return;
        log.LogInformation("Migrating {Database} back to {Migration}", name, _originalMigration);
        await _context.Database.MigrateWithLockAsync(_originalMigration, log);
    }

    public void CheckClear(IAcceptDataLoss consent)
    {
        if (!consent.AcceptDataLoss)
            throw new InvalidOperationException($"All data in {name} would be deleted. Pass --accept-data-loss to accept it.");
        // Fails when the tables have no order.
        var selfReferencing = Tables.FirstOrDefault(t => selfReferences(t).Any());
        if (selfReferencing != null && IsMySql)
            throw new NotSupportedException($"MySQL cannot delete all rows of {selfReferencing.DisplayName()} at once, because they refer to each other.");
    }

    /// <summary>Refuses models whose rows would not arrive as they are.</summary>
    public void CheckCopy()
    {
        foreach (var entity in _context.Model.GetEntityTypes().Where(e => !e.IsOwned()))
        {
            if (entity.HasSharedClrType)
                throw new NotSupportedException($"{entity.DisplayName()} has no class of its own, so it cannot be copied. Declare the join entity.");
            if (entity.FindPrimaryKey() is not { } key)
                throw new NotSupportedException($"{entity.DisplayName()} has no key, so it cannot be copied.");
            var hidden = entity.GetProperties().FirstOrDefault(p => p.IsShadowProperty() && p != entity.FindDiscriminatorProperty());
            if (hidden != null)
                throw new NotSupportedException($"{entity.DisplayName()}.{hidden.Name} exists only in the model, so its values would be lost. " +
                    "Add the property to the class.");
            if (Provider == SqlServer && key.Properties.Any(p => p.ValueGenerated == ValueGenerated.OnAdd && p.ClrType != typeof(Guid) && p.ClrType != typeof(string)))
                throw new NotSupportedException($"SQL Server makes the keys of {entity.DisplayName()} itself, so the rows cannot keep theirs.");
        }
        var design = designModelOf(_context).GetEntityTypes().ToArray();
        var nested = design.Where(e => e.IsOwned()).SelectMany(e => e.GetProperties()).Where(p => !p.IsShadowProperty())
            .Concat(design.SelectMany(complexPropertiesOf))
            .FirstOrDefault(replacesEmpty);
        if (nested != null)
            throw new NotSupportedException($"{nested.DeclaringType.DisplayName()}.{nested.Name} has a default in the database, which would replace " +
                "empty values. This cannot be checked for a class inside another one.");
        foreach (var table in Tables.Where(t => selfReferences(t).Any()))
        {
            if (selfReferences(table).Any(fk => fk.IsRequired))
                throw new NotSupportedException($"Every {table.DisplayName()} needs another one, so there is none to copy first.");
            if (table.GetDerivedTypesInclusive().SelectMany(t => t.GetProperties()).Any(p => p.IsConcurrencyToken && p.ValueGenerated != ValueGenerated.Never))
                throw new NotSupportedException($"{table.DisplayName()} refers to itself and has a row version, so its references cannot be copied.");
        }
    }

    /// <summary>Refuses rows of this database in which the target would replace an empty value with one that it makes itself.</summary>
    public async Task CheckRowsAsync(ManagedDatabase target)
    {
        var generated = designModelOf(target._context).GetEntityTypes()
            .Where(e => !e.IsOwned())
            .SelectMany(e => e.GetDeclaredProperties())
            .Where(replacesEmpty);
        foreach (var property in generated)
        {
            var entity = _context.Model.FindEntityType(property.DeclaringType.Name)!;
            if (await (Task<bool>)call(nameof(hasEmpty), entity, property))
                throw new NotSupportedException($"Some rows have no value ({property.Sentinel ?? "null"}) in {entity.DisplayName()}.{property.Name}. " +
                    $"The database would put its default there, so {name} cannot be copied as it is.");
        }
    }

    public async Task ClearAsync()
    {
        foreach (var table in Tables.Reverse())
        {
            log.LogInformation("Clearing table {Table}", table.DisplayName());
            await call(nameof(clear), table, table);
        }
    }

    public async Task CopyToAsync(ManagedDatabase target)
    {
        foreach (var table in Tables)
        {
            log.LogInformation("Copying table {Table}", table.DisplayName());
            await call(nameof(copy), table, target._context, table);
            await target.moveSequencesAsync(table.Name);
        }
    }

    // As the server tells it: one server has many names, and a connection string many spellings.
    private async Task<string> locationAsync()
    {
        var connection = _context.Database.GetDbConnection();
        if (Provider == Sqlite)
        {
            var path = Path.GetFullPath(connection.DataSource);
            return OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? path.ToUpperInvariant() : path;
        }
        var query = Provider switch
        {
            Postgres => "SELECT current_database() || ' ' || pg_postmaster_start_time(), current_schema()",
            SqlServer => "SELECT CONCAT(CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')), ' ', DB_ID(), ' ', CONVERT(varchar(30), create_date, 126)), SCHEMA_NAME() " +
                "FROM sys.databases WHERE database_id = DB_ID()",
            _ when IsMySql => "SELECT CONCAT(@@server_uuid, ' ', DATABASE()), ''",
            _ => null
        };
        var location = $"{connection.DataSource} {connection.Database} {_context.Schema}";
        if (query != null)
            try
            {
                await _context.Database.OpenConnectionAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = query;
                await using var reader = await command.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                    location = $"{reader.GetValue(0)} {_context.Schema ?? reader.GetValue(1)}";
            }
            catch (DbException ex)
            {
                // The target may not exist yet, and MariaDB does not know this query.
                log.LogDebug(ex, "The identity of {Database} is not known, so its connection string is used", name);
            }
            finally
            {
                await _context.Database.CloseConnectionAsync();
            }
        // Only PostgreSQL has names that differ in their case.
        return Provider == Postgres ? location : location.ToUpperInvariant();
    }

    // Default values are only in the design-time model.
    private static IModel designModelOf(DbContext context) => context.GetService<IDesignTimeModel>().Model;

    // Such a value never reaches the database: EF Core leaves it out, and the default takes its place.
    private static bool replacesEmpty(IProperty property) => property.ValueGenerated == ValueGenerated.OnAdd
        && !(property.TryGetDefaultValue(out var value) && Equals(value, property.Sentinel));

    private static IEnumerable<IProperty> complexPropertiesOf(ITypeBase type) => type.GetComplexProperties()
        .SelectMany(c => c.ComplexType.GetProperties().Concat(complexPropertiesOf(c.ComplexType)));

    // The link of a derived type to its own row in the table of the base type is not a reference to another row.
    private static IEnumerable<IForeignKey> selfReferences(IEntityType table) => table.GetDerivedTypesInclusive()
        .SelectMany(t => t.GetDeclaredForeignKeys())
        .Where(fk => fk.PrincipalEntityType.GetRootType() == table && !fk.Properties.SequenceEqual(fk.PrincipalKey.Properties));

    private static string[] nullableReferences(IEntityType table) =>
        [.. selfReferences(table).SelectMany(fk => fk.Properties).Where(p => p.IsNullable).Select(p => p.Name).Distinct()];

    private Task call(string method, IEntityType entity, params object[] args) =>
        (Task)typeof(ManagedDatabase).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(entity.ClrType).Invoke(this, args)!;

    private Task<bool> hasEmpty<T>(IProperty property) where T : class
    {
        var row = Expression.Parameter(typeof(T), "row");
        var value = Expression.Call(typeof(EF), nameof(EF.Property), [property.ClrType], row, Expression.Constant(property.Name));
        var isEmpty = Expression.Equal(value, Expression.Constant(property.Sentinel, property.ClrType));
        return _context.Set<T>().IgnoreQueryFilters().AnyAsync(Expression.Lambda<Func<T, bool>>(isEmpty, row));
    }

    private async Task clear<T>(IEntityType entity) where T : class
    {
        var rows = _context.Set<T>().IgnoreQueryFilters();
        if (entity.GetDerivedTypesInclusive().Select(t => t.GetTableName()).Distinct().Count() == 1)
        {
            await rows.ExecuteDeleteAsync();
            return;
        }
        // EF Core has no such command for a hierarchy that is spread over several tables.
        var all = await rows.ToArrayAsync();
        // Rows that refer to each other in a circle have no order in which they can be deleted.
        foreach (var reference in referencesIn(_context, nullableReferences(entity)))
            reference.CurrentValue = null;
        await _context.SaveChangesAsync();
        _context.RemoveRange(all);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private async Task copy<T>(DbContext target, IEntityType entity) where T : class
    {
        // A row can refer to one that comes later, so these references follow when all rows are there.
        var references = nullableReferences(entity);
        await foreach (var page in pages<T>(entity))
        {
            target.AddRange(page);
            foreach (var reference in referencesIn(target, references))
                reference.CurrentValue = null;
            fitTimes(target);
            await target.SaveChangesAsync();
            // The rows of the finished pages would fill the memory.
            target.ChangeTracker.Clear();
        }
        if (references.Length == 0)
            return;
        await foreach (var page in pages<T>(entity))
        {
            target.AttachRange(page);
            foreach (var reference in referencesIn(target, references))
                reference.IsModified = reference.CurrentValue != null;
            await target.SaveChangesAsync();
            target.ChangeTracker.Clear();
        }
    }

    private async IAsyncEnumerable<T[]> pages<T>(IEntityType entity) where T : class
    {
        var rows = _context.Set<T>().IgnoreQueryFilters().AsNoTracking();
        var ordered = false;
        foreach (var key in entity.FindPrimaryKey()!.Properties)
        {
            rows = rows.OrderBy(key.Name, desc: false, isThenBy: ordered);
            ordered = true;
        }
        for (var read = 0; ; read += PageSize)
        {
            var page = await rows.Skip(read).Take(PageSize).ToArrayAsync();
            yield return page;
            log.LogDebug("{Count} rows of {Table} copied", read + page.Length, entity.DisplayName());
            if (page.Length < PageSize)
                yield break;
        }
    }

    private static PropertyEntry[] referencesIn(DbContext target, string[] names) =>
    [
        .. target.ChangeTracker.Entries().SelectMany(entry => names
            .Where(property => entry.Metadata.FindProperty(property) != null)
            .Select(property => entry.Property(property)))
    ];

    // PostgreSQL has two types for a time. One takes only times in UTC, the other only times that are not; most databases tell neither.
    private static void fitTimes(DbContext target)
    {
        foreach (var property in target.ChangeTracker.Entries().SelectMany(e => e.Properties))
        {
            if (property.CurrentValue is not DateTime time || property.Metadata is not { PropertyInfo.CanWrite: true } metadata)
                continue;
            var kind = metadata.GetColumnType() switch
            {
                "timestamp with time zone" when time.Kind == DateTimeKind.Unspecified => DateTimeKind.Utc,
                "timestamp without time zone" => DateTimeKind.Unspecified,
                _ => time.Kind
            };
            if (kind != time.Kind)
                // Not through CurrentValue: it ignores a time that differs only in its kind.
                metadata.PropertyInfo.SetValue(property.EntityEntry.Entity, DateTime.SpecifyKind(time, kind));
        }
    }

    // PostgreSQL does not count the rows that bring their own number, so the next new row would get a number that is taken.
    private async Task moveSequencesAsync(string tableName)
    {
        if (Provider != Postgres)
            return;
        var sql = _context.GetService<ISqlGenerationHelper>();
        // The table of this database: the other one may have it in another schema.
        var table = designModelOf(_context).FindEntityType(tableName)!;
        foreach (var property in table.GetDerivedTypesInclusive().SelectMany(t => t.GetDeclaredProperties()).Where(isCounted))
        {
            var declaring = (IEntityType)property.DeclaringType;
            var moved = false;
            if (declaring.GetTableName() is { } ownTable)
            {
                var fullName = sql.DelimitIdentifier(ownTable, declaring.GetSchema());
                var column = property.GetColumnName();
#pragma warning disable EF1003 // The names come from the model and are quoted.
                var result = await _context.Database.SqlQueryRaw<long?>(
                    "SELECT setval(pg_get_serial_sequence({0}, {1})::regclass, " +
                    $"GREATEST((SELECT MAX({sql.DelimitIdentifier(column)}) FROM {fullName}), 0) + 1, false) AS \"Value\"",
                    fullName, column).ToListAsync();
#pragma warning restore EF1003
                moved = result is [not null];
            }
            if (!moved)
                log.LogWarning("The sequence behind {Entity}.{Property} is not known. Move it behind the highest value before the application adds rows",
                    declaring.DisplayName(), property.Name);
        }

        static bool isCounted(IProperty property) => property.ValueGenerated == ValueGenerated.OnAdd
            && !property.TryGetDefaultValue(out _)
            && property.GetDefaultValueSql()?.Contains("nextval", StringComparison.OrdinalIgnoreCase) != false
            && (property.ClrType == typeof(int) || property.ClrType == typeof(long) || property.ClrType == typeof(short));
    }
}
