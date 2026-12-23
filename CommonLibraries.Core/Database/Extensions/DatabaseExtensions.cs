using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CommonLibraries;

/// <summary>
/// Extension methods for the DbContext.Database property.
/// </summary>
public static class DatabaseExtensions
{
    /// <summary>EF Core's migrator, for what the other methods do not cover.</summary>
    public static IMigrator Migrator(this DatabaseFacade db) => db.GetService<IMigrator>();

    /// <summary>
    ///     Migrates the database to either a specified target migration or up to the latest
    ///     migration that exists in the <see cref="IMigrationsAssembly" />.
    /// </summary>
    /// <remarks>
    ///     See <see href="https://aka.ms/efcore-docs-migrations">Database migrations</see> for more information.
    /// </remarks>
    /// <param name="db">The database of the context.</param>
    /// <param name="targetMigration">
    ///     The target migration to migrate the database to, or <see langword="null" /> to migrate to the latest.
    /// </param>
    /// <param name="cancelToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    /// <exception cref="OperationCanceledException">If the <see cref="CancellationToken" /> is canceled.</exception>
    public static Task MigrateAsync(this DatabaseFacade db, string targetMigration,
        CancellationToken cancelToken = default) =>
        Migrator(db).MigrateAsync(targetMigration, cancelToken);


    /// <summary>
    ///     Generates a SQL script to migrate a database either in its entirety, or starting and
    ///     ending at specified migrations.
    /// </summary>
    /// <remarks>
    ///     See <see href="https://aka.ms/efcore-docs-migrations">Database migrations</see> for more information.
    /// </remarks>
    /// <param name="db">The database of the context.</param>
    /// <param name="fromMigration">
    ///     The migration to start from, or <see langword="null" /> to start from the empty database.
    /// </param>
    /// <param name="toMigration">
    ///     The target migration to migrate the database to, or <see langword="null" /> to migrate to the latest.
    /// </param>
    /// <param name="options">
    ///     The options to use when generating SQL for migrations.
    /// </param>
    /// <returns>The generated script.</returns>
    public static string MigrateGenerateScript(this DatabaseFacade db, string? fromMigration = null,
        string? toMigration = null, MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default) => Migrator(db).GenerateScript(fromMigration, toMigration, options);
}
