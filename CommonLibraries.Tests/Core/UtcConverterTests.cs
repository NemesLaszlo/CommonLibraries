using CommonLibraries.AspNetCore.HostedJobs.Runs;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Core;

[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class UtcConverterTests(DatabaseEngine engine)
{
    // With a part below a microsecond, which PostgreSQL and MySQL would round.
    private static readonly DateTime utc = new DateTime(2026, 3, 28, 2, 0, 0, DateTimeKind.Utc).AddTicks(1234567);

    [Test]
    public async Task Every_time_comes_back_in_utc()
    {
        await using var database = await StoreDatabase.CreateAsync(engine);
        await using var db = database.Open();
        db.JobRuns.AddRange(
            new JobRun { Job = "utc", LastClaim = utc },
            new JobRun { Job = "local", LastClaim = utc.ToLocalTime() },
            new JobRun { Job = "unspecified", LastClaim = DateTime.SpecifyKind(utc, DateTimeKind.Unspecified) });
        await db.SaveChangesAsync();

        var stored = await db.JobRuns.AsNoTracking().Select(r => r.LastClaim).ToListAsync();
        Assert.That(stored, Is.All.EqualTo(utc.AddTicks(-7)));
        Assert.That(stored.Select(t => t.Kind), Is.All.EqualTo(DateTimeKind.Utc));
        Assert.That(await db.JobRuns.CountAsync(r => r.LastClaim == utc.ToLocalTime()), Is.EqualTo(3), "a filter is converted too");
    }
}
