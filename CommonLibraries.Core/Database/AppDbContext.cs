using CommonLibraries.Core.Database.Populate;
using CommonLibraries.Core.Database.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CommonLibraries;

/// <summary>
/// A <see cref="DbContext"/> that puts its tables into the schema given to <c>UseSchema</c>, and lets every entity that
/// implements <see cref="IDbModel"/> configure itself.
/// </summary>
public class AppDbContext(DbContextOptions options) : DbContext(options), IDbContextSchema
{
    private readonly DbContextOptions _options = options;

    /// <inheritdoc />
    public string? Schema { get; } = options.FindExtension<SchemaDbContextOptionsExtension>()?.Schema;

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (!string.IsNullOrEmpty(Schema))
            modelBuilder.HasDefaultSchema(Schema);
        var configured = new HashSet<Type>();
        // Again and again, because the configuration of an entity can bring new entities into the model.
        while (modelBuilder.Model.GetEntityTypes().Select(e => e.ClrType).FirstOrDefault(isNew) is { } type)
        {
            configured.Add(type);
            ((IDbModel)Activator.CreateInstance(type, nonPublic: true)!).OnModelCreating(modelBuilder);
        }

        bool isNew(Type type) => typeof(IDbModel).IsAssignableFrom(type) && !type.IsAbstract && !configured.Contains(type);
    }

    /// <summary>Fills the tables with random data, except those marked with <c>LeaveOutOfPopulate</c>. Needs a constructor that takes only the options.</summary>
    /// <param name="recordsPerTable">Rows to create in each table. Fewer are created when unique values run out.</param>
    /// <param name="uniqueRecords">How many different rows to generate; their values are used again for the rest.</param>
    /// <param name="log">Receives the progress.</param>
    /// <param name="cancelToken">Stops the generation between two pages.</param>
    public Task Populate(long recordsPerTable, int uniqueRecords, ILogger log, CancellationToken cancelToken = default) =>
        new Populator(recordsPerTable, uniqueRecords, log, createAnother).PopulateAsync(cancelToken);

    private DbContext createAnother()
    {
        try
        {
            return (DbContext)Activator.CreateInstance(GetType(), _options)!;
        }
        catch (MissingMethodException ex)
        {
            throw new InvalidOperationException($"{GetType().Name} needs a constructor that takes only its DbContextOptions.", ex);
        }
    }
}
