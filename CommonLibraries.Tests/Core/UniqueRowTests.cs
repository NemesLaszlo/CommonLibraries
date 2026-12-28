using System.Data.Common;
using CommonLibraries.AspNetCore.HostedJobs.Runs;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CommonLibraries.Tests.Core;

[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class UniqueRowTests(DatabaseEngine engine)
{
    private StoreDatabase _database = null!;

    [OneTimeSetUp]
    public async Task Create() => _database = await StoreDatabase.CreateAsync(engine);

    [OneTimeTearDown]
    public async Task Delete()
    {
        if (_database != null)
            await _database.DisposeAsync();
    }

    [Test]
    public async Task Only_the_first_one_saves_the_row()
    {
        Assert.That(await trySaveAsync("same"), Is.True);
        Assert.That(await trySaveAsync("same"), Is.False);
    }

    [Test]
    public async Task Of_two_who_wait_for_a_third_one_that_gives_up_one_saves_the_row()
    {
        for (var round = 0; round < 5; round++)
        {
            var job = $"round {round}";
            await using var third = _database.Open();
            await using var transaction = await third.BeginAsync();
            third.JobRuns.Add(new JobRun { Job = job });
            await third.SaveChangesAsync();
            var saved = Enumerable.Range(0, 2).Select(_ => Task.Run(() => trySaveAsync(job))).ToArray();
            await Task.Delay(TimeSpan.FromMilliseconds(500));
            Assert.That(saved.Any(s => s.IsCompleted), Is.False, "nobody waited for the third one");
            await transaction.RollbackAsync();
            Assert.That(await Task.WhenAll(saved), Is.EquivalentTo([true, false]));
        }
    }

    [Test]
    public async Task Another_error_is_not_taken_for_a_row_of_somebody_else()
    {
        await using var empty = new StoreDatabase(engine);
        await using var db = empty.Open();
        db.JobRuns.Add(new JobRun { Job = "no table" });
        Assert.That(() => db.TrySaveUniqueAsync(), Throws.Exception);
    }

    private async Task<bool> trySaveAsync(string job)
    {
        await using var db = _database.Open();
        db.JobRuns.Add(new JobRun { Job = job });
        return await db.TrySaveUniqueAsync();
    }
}

public class DeadlockTests
{
    [Test]
    public async Task After_a_deadlock_it_tries_again()
    {
        await using var db = new DeadlockedDb(4);
        Assert.That(await db.TrySaveUniqueAsync(), Is.True);
        Assert.That(db.Saves, Is.EqualTo(5));
    }

    [Test]
    public async Task It_does_not_try_forever()
    {
        await using var db = new DeadlockedDb(int.MaxValue);
        Assert.That(() => db.TrySaveUniqueAsync(), Throws.InvalidOperationException);
        Assert.That(db.Saves, Is.EqualTo(5));
    }

    /// <summary>Fails with a deadlock, in the wrapping that EF Core uses for SQL Server.</summary>
    private sealed class DeadlockedDb(int failures) : IDbContext
    {
        public int Saves { get; private set; }

        public DatabaseFacade Database => throw new NotSupportedException();

        public int SaveChanges() => throw new NotSupportedException();

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => ++Saves <= failures
            ? throw new InvalidOperationException("An error", new DbUpdateException("An error", new Deadlock()))
            : Task.FromResult(1);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Deadlock : DbException
    {
        public override string SqlState => "40P01";
    }
}
