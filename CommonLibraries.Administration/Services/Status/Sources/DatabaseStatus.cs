using System.Data.Common;
using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Core.Database.MigrationLock;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Administration.Services.Status.Sources;

/// <summary>Which database the application uses, and whether it answers.</summary>
internal sealed class DatabaseStatus(IAdministrationDbContext db, ILogger<DatabaseStatus> log) : IStatusSource
{
    private const string Section = "Database";

    public async Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken)
    {
        // Only these parts of the connection string. The user and the password are never shown.
        var connection = db.Database.GetDbConnection();
        var isFile = db.Database.ProviderName == MigrationLockFactory.SqliteProvider;
        var lines = new List<StatusLine> { StatusLine.Text(Section, "Engine", engineOf(db.Database.ProviderName ?? "")) };
        if (isFile)
            lines.Add(StatusLine.Text(Section, "Name", Path.GetFileName(connection.DataSource)));
        else
            lines.AddRange([StatusLine.Text(Section, "Server", connection.DataSource), StatusLine.Text(Section, "Name", connection.Database)]);

        var version = await readVersionAsync(connection, cancelToken);
        lines.Add(StatusLine.YesNo(Section, "Connected", version != null, version != null ? StatusState.Ok : StatusState.Error));
        if (version != null)
            lines.Add(StatusLine.Text(Section, "Version", version));
        return lines;
    }

    /// <summary>The version that the server says, or null when there is no connection.</summary>
    private async Task<string?> readVersionAsync(DbConnection connection, CancellationToken cancelToken)
    {
        try
        {
            await db.Database.OpenConnectionAsync(cancelToken);
            var version = connection.ServerVersion;
            await db.Database.CloseConnectionAsync();
            return version;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "The status page cannot connect to the database");
            return null;
        }
    }

    private static string engineOf(string provider) => provider switch
    {
        MigrationLockFactory.PostgresProvider => "PostgreSQL",
        MigrationLockFactory.SqlServerProvider => "SQL Server",
        MigrationLockFactory.SqliteProvider => "SQLite",
        _ when MigrationLockFactory.MySqlProviders.Contains(provider) => "MySQL",
        _ => provider
    };
}
