using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Core.Database.Schema;

/// <summary>Carries the schema of <c>UseSchema</c> in the options of a context.</summary>
public class SchemaDbContextOptionsExtension(string schema) : IDbContextOptionsExtension
{
    /// <summary>The schema of the tables.</summary>
    public string Schema { get; } = schema;

    /// <inheritdoc />
    public DbContextOptionsExtensionInfo Info => new ExtensionInfo(this);

    /// <inheritdoc />
    public void ApplyServices(IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public void Validate(IDbContextOptions options)
    {
    }

    private sealed class ExtensionInfo(SchemaDbContextOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false;

        public override string LogFragment => $"Schema={extension.Schema} ";

        // The schema is read from the options, never from a service, so contexts with different schemas share their services.
        public override int GetServiceProviderHashCode() => 0;

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) =>
            debugInfo["CommonLibraries:Schema"] = extension.Schema;
    }
}
