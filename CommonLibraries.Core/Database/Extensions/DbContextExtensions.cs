using CommonLibraries.Core.Database.Populate;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CommonLibraries;

/// <summary>Extension methods for any <see cref="DbContext"/>.</summary>
public static class DbContextExtensions
{
    /// <summary>
    /// Fills the tables with random data, parents before children, except those marked with <c>LeaveOutOfPopulate</c>. Meant for
    /// development and load tests.
    /// </summary>
    /// <param name="db">Only selects the extension; the contexts used come from <paramref name="dbContextFactory"/>.</param>
    /// <param name="recordsPerTable">Rows to create in each table. Fewer are created when unique values run out.</param>
    /// <param name="uniqueRecords">How many different rows to generate; their values are used again for the rest.</param>
    /// <param name="log">Receives the progress.</param>
    /// <param name="dbContextFactory">Creates a new context for each page of rows.</param>
    /// <param name="cancelToken">Stops the generation between two pages.</param>
    /// <exception cref="InvalidOperationException">Tables refer to each other in a circle.</exception>
    public static Task PopulateWithRandomData(this DbContext db, long recordsPerTable, int uniqueRecords, ILogger log,
        Func<DbContext> dbContextFactory, CancellationToken cancelToken = default) =>
        new Populator(recordsPerTable, uniqueRecords, log, dbContextFactory).PopulateAsync(cancelToken);
}
