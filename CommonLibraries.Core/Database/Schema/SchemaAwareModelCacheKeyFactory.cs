using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CommonLibraries.Core.Database.Schema;

/// <summary>Caches one model per context type and schema. EF Core's own factory knows only the type.</summary>
public class SchemaAwareModelCacheKeyFactory : IModelCacheKeyFactory
{
    // The design-time flag must stay in the key: EF Core keeps the read-optimized model and the full one under the same
    // factory, and creating a missing database needs the full one.
    /// <inheritdoc />
    public object Create(DbContext context, bool designTime) =>
        (context.GetType(), (context as IDbContextSchema)?.Schema, designTime);
}
