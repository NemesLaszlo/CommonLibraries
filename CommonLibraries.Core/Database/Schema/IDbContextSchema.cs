namespace CommonLibraries.Core.Database.Schema;

/// <summary>Tells the database schema in use. A migration can ask for it in its constructor.</summary>
public interface IDbContextSchema
{
    /// <summary>The schema, or null for the default of the database.</summary>
    string? Schema { get; }
}

/// <inheritdoc cref="IDbContextSchema" />
public class DbContextSchema(string? schema) : IDbContextSchema
{
    /// <inheritdoc />
    public string? Schema { get; } = schema;
}
