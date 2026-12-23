using System.Collections;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Internal;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace CommonLibraries.Core.Database.Schema;

#pragma warning disable EF1001 // MigrationsAssembly is EF Core's only extension point for changing a migration before it runs.

/// <summary>
/// Moves the operations of every migration into the schema given to <c>UseSchema</c>, so one set of migrations serves
/// installations with different schemas. A migration may also take an <see cref="IDbContextSchema"/> in its constructor,
/// for its raw SQL.
/// </summary>
public class SchemaAwareMigrationsAssembly(
    ICurrentDbContext currentContext,
    IDbContextOptions options,
    IMigrationsIdGenerator idGenerator,
    IDiagnosticsLogger<DbLoggerCategory.Migrations> logger)
    : MigrationsAssembly(currentContext, options, idGenerator, logger)
{
    private const string NewSchema = "NewSchema";

    private static readonly HashSet<string> schemaProperties = ["Schema", "PrincipalSchema", NewSchema];

    private readonly string? _schema = options.FindExtension<SchemaDbContextOptionsExtension>()?.Schema;

    /// <summary>
    /// The last known model, in the same schema. Without it EF Core would report the schema as a model change that has no
    /// migration, and refuse to migrate.
    /// </summary>
    public override ModelSnapshot? ModelSnapshot => base.ModelSnapshot is { } snapshot && !string.IsNullOrEmpty(_schema)
        ? new SnapshotInSchema(snapshot, _schema)
        : base.ModelSnapshot;

    /// <inheritdoc />
    public override Migration CreateMigration(TypeInfo migrationClass, string activeProvider)
    {
        ArgumentNullException.ThrowIfNull(activeProvider);
        var takesSchema = migrationClass.DeclaredConstructors.Any(c =>
            c.GetParameters() is [var only] && only.ParameterType == typeof(IDbContextSchema));
        var migration = (Migration)(takesSchema
            ? Activator.CreateInstance(migrationClass.AsType(), new DbContextSchema(_schema))!
            : Activator.CreateInstance(migrationClass.AsType())!);
        migration.ActiveProvider = activeProvider;
        if (string.IsNullOrEmpty(_schema))
            return migration;
        var original = migration.TargetModel.GetDefaultSchema();
        foreach (var operation in migration.UpOperations.Concat(downOperationsOf(migration)))
            moveToSchema(operation, original, _schema);
        // Operations that insert data look their table up in this model.
        if (migration.TargetModel is IMutableModel targetModel)
            targetModel.SetDefaultSchema(_schema);
        // The migrations do not know the schema, so none of them creates it. This operation does nothing when there is one.
        if (migrationClass == Migrations.Values.FirstOrDefault() && migration.UpOperations is IList<MigrationOperation> { IsReadOnly: false } up)
            up.Insert(0, new EnsureSchemaOperation { Name = _schema });
        return migration;
    }

    // A migration that cannot be taken back throws here. EF Core asks again when it needs the operations, and reports it then.
    private static IReadOnlyList<MigrationOperation> downOperationsOf(Migration migration)
    {
        try
        {
            return migration.DownOperations;
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static void moveToSchema(object operation, string? original, string schema)
    {
        // The new schema comes last, because it depends on the old one.
        foreach (var property in operation.GetType().GetProperties().Where(p => p.GetIndexParameters().Length == 0).OrderBy(p => p.Name == NewSchema))
        {
            // Columns and constraints of a created table are operations of their own.
            if (property.PropertyType.IsGenericType && typeof(IEnumerable).IsAssignableFrom(property.PropertyType))
            {
                foreach (var nested in (property.GetValue(operation) as IEnumerable ?? Array.Empty<object>()).OfType<MigrationOperation>())
                    moveToSchema(nested, original, schema);
            }
            else if (schemaProperties.Contains(property.Name))
            {
                var own = property.GetValue(operation) as string;
                // A table that the model puts into a schema of its own stays there, also when it gets a new name only.
                if (property.CanWrite && (own == null || own == original))
                    property.SetValue(operation, property.Name == NewSchema && own == null
                        ? operation.GetType().GetProperty("Schema")!.GetValue(operation)
                        : schema);
            }
            else if (property.Name.Contains("Schema", StringComparison.Ordinal))
                throw new NotSupportedException($"{operation.GetType().Name}.{property.Name} is not known, so the migration " +
                    "cannot be moved to another schema.");
        }
    }

    private sealed class SnapshotInSchema(ModelSnapshot snapshot, string schema) : ModelSnapshot
    {
        private static readonly MethodInfo buildModel =
            typeof(ModelSnapshot).GetMethod(nameof(BuildModel), BindingFlags.Instance | BindingFlags.NonPublic)!;

        protected override void BuildModel(ModelBuilder modelBuilder)
        {
            buildModel.Invoke(snapshot, [modelBuilder]);
            modelBuilder.HasDefaultSchema(schema);
        }
    }
}
