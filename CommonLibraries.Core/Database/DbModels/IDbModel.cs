using Microsoft.EntityFrameworkCore;

namespace CommonLibraries;

/// <summary>An entity that configures itself when <see cref="AppDbContext"/> builds its model.</summary>
public interface IDbModel
{
    /// <summary>Adds the entity's configuration to the model.</summary>
    void OnModelCreating(ModelBuilder builder);
}
