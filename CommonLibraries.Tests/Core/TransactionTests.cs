using CommonLibraries.AspNetCore.HostedJobs.Runs;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Core;

[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class TransactionTests(DatabaseEngine engine)
{
    // SQLite is not here: only one can write while a transaction is open.
    [Test]
    public async Task A_transaction_sees_what_others_commit_meanwhile()
    {
        await using var database = await StoreDatabase.CreateAsync(engine);
        await using var db = database.Open();
        await using var transaction = await db.BeginAsync();
        Assert.That(await db.JobRuns.CountAsync(), Is.Zero);

        await using var other = database.Open();
        other.JobRuns.Add(new JobRun { Job = "other" });
        await other.SaveChangesAsync();
        Assert.That(await db.JobRuns.CountAsync(), Is.EqualTo(1));
    }
}
