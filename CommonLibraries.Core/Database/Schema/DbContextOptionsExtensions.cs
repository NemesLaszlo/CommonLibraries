using CommonLibraries.Core.Database.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CommonLibraries;

/// <summary>Extension methods for the options of a context.</summary>
public static class DbContextOptionsExtensions
{
    /// <summary>
    /// Puts the tables and migrations of an <see cref="AppDbContext"/> into <paramref name="schema"/>. Null or empty keeps
    /// the default schema of the database. Call it after <c>UseNpgsql</c> or its like: the table with the applied migrations
    /// then goes into the schema too, unless <c>MigrationsHistoryTable</c> names another one.
    /// </summary>
    public static DbContextOptionsBuilder UseSchema(this DbContextOptionsBuilder builder, string? schema)
    {
        // Without a schema too, for migrations that ask for it in their constructor.
        builder.ReplaceService<IMigrationsAssembly, SchemaAwareMigrationsAssembly>();
        if (string.IsNullOrEmpty(schema))
            return builder;
        builder.ReplaceService<IModelCacheKeyFactory, SchemaAwareModelCacheKeyFactory>();
        var extensions = (IDbContextOptionsBuilderInfrastructure)builder;
        extensions.AddOrUpdateExtension(new SchemaDbContextOptionsExtension(schema));
        if (builder.Options.Extensions.OfType<RelationalOptionsExtension>().FirstOrDefault() is { MigrationsHistoryTableSchema: null } provider)
            extensions.AddOrUpdateExtension(provider.WithMigrationsHistoryTableSchema(schema));
        return builder;
    }
}
