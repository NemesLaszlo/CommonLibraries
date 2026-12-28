using CommonLibraries.AspNetCore.Database;
using CommonLibraries.Core.Settings;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries;

public partial class CommonServicesBuilder
{
    /// <summary>
    /// Registers <typeparamref name="TDb"/> for the engine in the section <c>ConnectionStrings</c>, and the <see cref="DatabaseConnection"/>.
    /// </summary>
    /// <param name="configuration">The settings.</param>
    /// <param name="factory">The engines of the application.</param>
    /// <returns>Which database it is, for the log.</returns>
    /// <exception cref="InvalidOperationException">The settings are wrong. The message names all problems.</exception>
    public DatabaseInfo AddDatabase<TDb>(IConfiguration configuration, AppDbFactory<TDb> factory) where TDb : AppDbContext
    {
        var settings = new SettingsReader(configuration);
        var database = factory.ReadSettings(settings);
        if (settings.Problems.Count > 0)
            throw new InvalidOperationException(string.Join(" ", settings.Problems));

        services.AddSingleton(database);
        factory.Register(services, database);
        return factory.Describe(database);
    }
}

public partial class CommonInitBuilder
{
    /// <summary>Creates or updates the database. When several servers start together, one does it and the others wait.</summary>
    /// <typeparam name="TDb">The context of the application.</typeparam>
    /// <param name="cancelToken">Stops it.</param>
    public async Task MigrateDatabaseAsync<TDb>(CancellationToken cancelToken = default) where TDb : AppDbContext
    {
        await using var scope = builder.ApplicationServices.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TDb>().Database;

        // Fails when the server is away or refuses the login; a missing database is fine. The lock would first log a warning with a stack
        // trace, and then go on to the same failure.
        await database.GetService<IRelationalDatabaseCreator>().ExistsAsync(cancelToken);

        await database.MigrateWithLockAsync(scope.ServiceProvider.GetRequiredService<ILogger<TDb>>(), cancelToken: cancelToken);
    }
}
