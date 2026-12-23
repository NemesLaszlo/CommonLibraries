using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries;

/// <summary>Base class of an entity that holds its own EF Core configuration.</summary>
/// <typeparam name="TImplementation">The entity itself.</typeparam>
public abstract class DbModel<TImplementation> : IDbModel where TImplementation : class
{
    /// <inheritdoc />
    public void OnModelCreating(ModelBuilder builder) => OnModelCreating(builder.Entity<TImplementation>());

    /// <summary>Configures the entity: keys, indexes, relations, column types.</summary>
    protected virtual void OnModelCreating(EntityTypeBuilder<TImplementation> builder)
    {
    }
}
