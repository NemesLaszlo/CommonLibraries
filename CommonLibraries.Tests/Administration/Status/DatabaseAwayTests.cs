using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Services.Status.Sources;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonLibraries.Tests.Administration.Status;

/// <summary>The lines about a database that does not answer.</summary>
public class DatabaseAwayTests
{
    [Test]
    public async Task It_says_where_the_database_should_be_but_not_who_signs_in_there()
    {
        // Nothing listens on this port.
        var options = new DbContextOptionsBuilder<AdministrationTestDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=shop;Username=clerk;Password=hunter2").Options;
        await using var db = new AdministrationTestDbContext(options);
        var lines = await new DatabaseStatus(db, NullLogger<DatabaseStatus>.Instance).GetAsync(CancellationToken.None);
        Assert.That(lines.Select(l => (l.Name, l.Value, l.State)), Is.EqualTo(new[]
        {
            ("Engine", "PostgreSQL", StatusState.None), ("Server", "tcp://127.0.0.1:1", StatusState.None), ("Name", "shop", StatusState.None),
            ("Connected", "false", StatusState.Error)
        }));
    }
}
