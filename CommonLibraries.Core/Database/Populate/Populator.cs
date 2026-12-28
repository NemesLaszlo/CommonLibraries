using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Core.Database.Populate;

/// <summary>
/// Fills the tables of a model with random rows, parents before children. Keys, unique values and references are made for
/// every row; the other values come from a limited set of generated rows, which keeps large tables quick to build.
/// </summary>
internal sealed class Populator(long recordsPerTable, int uniqueRecords, ILogger log, Func<DbContext> contextFactory)
{
    private const int PageSize = 1000;
    // Children pick their parents from these, so a huge parent table does not fill the memory.
    private const int KeptParents = 10_000;
    private const int LongestText = 200;
    private const int AttemptsPerRow = 20;

    private readonly Dictionary<string, List<Dictionary<string, object?>>> _parents = [];
    private int _counter = RandomNumberGenerator.GetInt32(1, 1_000_000);

    public async Task PopulateAsync(CancellationToken cancelToken = default)
    {
        IEntityType[] entities;
        await using (var context = contextFactory())
            entities = [.. context.Model.GetModelsInOrderOfSafeCreation()
                .Where(e => !e.IsLeftOutOfPopulate() && !e.IsOwned() && !e.IsAbstract() && !e.HasSharedClrType && e.FindPrimaryKey() != null)];
        foreach (var entity in entities)
            await populate(entity, cancelToken);
        log.LogInformation("Data generated");
    }

    private async Task populate(IEntityType entity, CancellationToken cancelToken)
    {
        log.LogInformation("Generating {Count} records for table {Table}", recordsPerTable, entity.GetTableName());
        var samples = new List<Dictionary<IProperty, object?>>();
        var used = new Dictionary<string, HashSet<string>>();
        long inserted = 0;
        for (long done = 0; done < recordsPerTable; done += PageSize)
        {
            cancelToken.ThrowIfCancellationRequested();
            await using var context = contextFactory();
            var entries = new List<EntityEntry>();
            for (var row = done; row < Math.Min(done + PageSize, recordsPerTable); row++)
                if (createRow(entity, row, samples, used) is { } values)
                    entries.Add(add(context, entity, values));
            try
            {
                await context.SaveChangesAsync(cancelToken);
            }
            catch (DbUpdateException ex)
            {
                throw new InvalidOperationException($"Failed to insert the generated records into {entity.GetTableName()}. When a check " +
                    $"constraint refused them, give its columns fitting values with {nameof(PopulateExtensions.CorrectInPopulate)}() in the model.", ex);
            }
            keepAsParents(entity, entries);
            inserted += entries.Count;
            log.LogDebug("{Inserted} of {Count} records inserted into {Table}", inserted, recordsPerTable, entity.GetTableName());
        }
        if (inserted < recordsPerTable)
            log.LogInformation("{Table} got {Inserted} records: no more unique combinations were found", entity.GetTableName(), inserted);
    }

    private static EntityEntry add(DbContext context, IEntityType entity, Dictionary<IProperty, object?> values)
    {
        var entry = context.Entry(Activator.CreateInstance(entity.ClrType, nonPublic: true)!);
        foreach (var (property, value) in values)
            entry.Property(property.Name).CurrentValue = value;
        entity.CorrectInPopulate(entry.Entity);
        entry.State = EntityState.Added;
        return entry;
    }

    // Null when no row could be found that keeps the keys and the unique indexes unique.
    private Dictionary<IProperty, object?>? createRow(IEntityType entity, long row, List<Dictionary<IProperty, object?>> samples,
        Dictionary<string, HashSet<string>> used)
    {
        // The others get their value from the database, or from EF Core when the row is added.
        var discriminator = entity.FindDiscriminatorProperty();
        var properties = entity.GetProperties()
            .Where(p => !p.IsForeignKey() && p.ValueGenerated == ValueGenerated.Never && p != discriminator)
            .ToArray();
        var sampleCount = Math.Max(1, uniqueRecords);
        if (samples.Count < sampleCount)
            samples.Add(properties.Where(p => !isUnique(p))
                .ToDictionary(p => p, p => p.IsNullable && Random.Shared.Next(2) == 0 ? null : randomValue(p)));
        var sample = samples[(int)(row % samples.Count)];

        for (var attempt = 0; attempt < AttemptsPerRow; attempt++)
        {
            var values = new Dictionary<IProperty, object?>(sample);
            foreach (var property in properties.Where(isUnique))
                values[property] = uniqueValue(property);
            foreach (var foreignKey in entity.GetForeignKeys())
                refer(foreignKey, values);
            if (reserve(entity, values, used))
                return values;
        }
        return null;
    }

    private void refer(IForeignKey foreignKey, Dictionary<IProperty, object?> values)
    {
        var parents = _parents.GetValueOrDefault(foreignKey.PrincipalEntityType.Name);
        if (parents == null || (!foreignKey.IsRequired && Random.Shared.Next(2) == 0))
        {
            if (foreignKey.IsRequired)
                throw new InvalidOperationException($"{foreignKey.DeclaringEntityType.DisplayName()} needs a " +
                    $"{foreignKey.PrincipalEntityType.DisplayName()}, and none was generated before it.");
            foreach (var property in foreignKey.Properties.Where(p => p.IsNullable))
                values[property] = null;
            return;
        }
        var parent = parents[Random.Shared.Next(parents.Count)];
        for (var i = 0; i < foreignKey.Properties.Count; i++)
            values[foreignKey.Properties[i]] = parent[foreignKey.PrincipalKey.Properties[i].Name];
    }

    private static bool reserve(IEntityType entity, Dictionary<IProperty, object?> values, Dictionary<string, HashSet<string>> used)
    {
        var groups = entity.GetKeys().Select(k => k.Properties)
            .Concat(entity.GetIndexes().Where(i => i.IsUnique).Select(i => i.Properties))
            .Where(properties => properties.All(p => values.GetValueOrDefault(p) != null))
            .Select(properties => (
                Name: string.Join(",", properties.Select(p => p.Name)),
                Value: string.Join("\u001f", properties.Select(p => Convert.ToString(values[p], CultureInfo.InvariantCulture)))))
            .ToArray();
        if (groups.Any(g => used.GetValueOrDefault(g.Name)?.Contains(g.Value) == true))
            return false;
        foreach (var (name, value) in groups)
            used.GetOrCreate(name).Add(value);
        return true;
    }

    private void keepAsParents(IEntityType entity, List<EntityEntry> entries)
    {
        for (var type = entity; type != null; type = type.BaseType)
        {
            var kept = _parents.GetOrCreate(type.Name);
            var names = type.GetKeys().SelectMany(k => k.Properties).Select(p => p.Name).Distinct().ToArray();
            kept.AddRange(entries.Take(KeptParents - kept.Count).Select(e => names.ToDictionary(n => n, n => e.Property(n).CurrentValue)));
        }
    }

    private static bool isUnique(IProperty property) => property.IsKey() || property.IsUniqueIndex();

    private object uniqueValue(IProperty property)
    {
        var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        if (type == typeof(string))
        {
            var text = Interlocked.Increment(ref _counter).ToString("x", CultureInfo.InvariantCulture) + Guid.NewGuid().ToString("N");
            return property.GetMaxLength() is { } length && length < text.Length ? text[..length] : text;
        }
        return type == typeof(int) || type == typeof(long)
            ? Convert.ChangeType(Interlocked.Increment(ref _counter), type, CultureInfo.InvariantCulture)
            : randomValue(property);
    }

    private static object randomValue(IProperty property)
    {
        var random = Random.Shared;
        var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        if (type.IsEnum)
        {
            var values = Enum.GetValues(type);
            return values.GetValue(random.Next(values.Length))!;
        }
        // PostgreSQL takes a time in UTC for timestamptz only, and no other time for it.
        var time = new DateTime(random.Next(2000, 2050), 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(random.Next(0, 365 * 24 * 60 * 60));
        return type switch
        {
            _ when type == typeof(string) => random.GetString("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ",
                Math.Min(property.GetMaxLength() ?? 8, LongestText)),
            _ when type == typeof(Guid) => Guid.NewGuid(),
            _ when type == typeof(bool) => random.Next(2) == 0,
            _ when type == typeof(byte) => (byte)random.Next(byte.MaxValue + 1),
            _ when type == typeof(short) => (short)random.Next(short.MaxValue),
            _ when type == typeof(int) => random.Next(),
            _ when type == typeof(long) => (long)random.Next(),
            _ when type == typeof(float) => (float)Math.Round(random.NextDouble() * 1000, 2),
            _ when type == typeof(double) => Math.Round(random.NextDouble() * 1000, 2),
            _ when type == typeof(decimal) => random.Next(100_000) / 100m,
            _ when type == typeof(char) => (char)random.Next('a', 'z' + 1),
            _ when type == typeof(DateTime) => property.GetColumnType() == "timestamp without time zone" ? DateTime.SpecifyKind(time, DateTimeKind.Unspecified) : time,
            _ when type == typeof(DateTimeOffset) => new DateTimeOffset(time),
            _ when type == typeof(DateOnly) => DateOnly.FromDateTime(time),
            _ when type == typeof(TimeOnly) => new TimeOnly(random.Next(24), random.Next(60), random.Next(60)),
            _ when type == typeof(TimeSpan) => TimeSpan.FromSeconds(random.Next(24 * 60 * 60)),
            _ when type == typeof(byte[]) => RandomNumberGenerator.GetBytes(Math.Min(property.GetMaxLength() ?? 16, LongestText)),
            _ => throw new NotSupportedException(
                $"No random values can be made for {property.DeclaringType.DisplayName()}.{property.Name} ({type.Name}).")
        };
    }
}
