using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Core;

[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class UniqueViolationTests(DatabaseEngine engine)
{
    private sealed class Thing
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string Name { get; set; } = "";

        public Guid? OwnerId { get; set; }

        public Guid? KeeperId { get; set; }
    }

    private sealed class ThingContext(DbContextOptions options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<Thing>(thing =>
        {
            thing.Property(t => t.Name).HasMaxLength(50);
            thing.HasIndex(t => t.Name).IsUnique();
            thing.HasOne<Thing>().WithMany().HasForeignKey(t => t.OwnerId);
            thing.HasOne<Thing>().WithMany().HasForeignKey(t => t.KeeperId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    private readonly Thing _first = new() { Name = "first" };
    private EngineDatabase _database = null!;

    [OneTimeSetUp]
    public async Task Create()
    {
        EngineDatabase.NeedServer(engine);
        _database = new EngineDatabase(engine);
        await using var db = open();
        await db.Database.EnsureCreatedAsync();
        db.Add(_first);
        await db.SaveChangesAsync();
    }

    [OneTimeTearDown]
    public async Task Delete()
    {
        if (_database != null)
            await _database.DisposeAsync();
    }

    [Test]
    public async Task A_unique_index_counts() => Assert.That(await isUniqueViolation(new Thing { Name = _first.Name }), Is.True);

    [Test]
    public async Task A_primary_key_counts() => Assert.That(await isUniqueViolation(new Thing { Id = _first.Id, Name = "other" }), Is.True);

    [Test]
    public async Task A_foreign_key_is_something_else()
    {
        var orphan = await errorOf(new Thing { Name = "orphan", OwnerId = Guid.NewGuid() });
        Assert.That((orphan.IsUniqueViolation(), orphan.IsForeignKeyViolation(), orphan.IsDeadlock()), Is.EqualTo((false, true, false)));
        Assert.That((await errorOf(new Thing { Name = _first.Name })).IsForeignKeyViolation(), Is.False);
    }

    [Test]
    public async Task A_row_that_others_need_cannot_be_deleted([Values] bool restrict)
    {
        var owner = new Thing { Name = $"owner {restrict}" };
        await using var db = open();
        db.AddRange(owner, new Thing
        {
            Name = $"owned {restrict}",
            OwnerId = restrict ? null : owner.Id,
            KeeperId = restrict ? owner.Id : null
        });
        await db.SaveChangesAsync();
        var refused = await Assert.CatchAsync(() => db.Set<Thing>().Where(t => t.Id == owner.Id).ExecuteDeleteAsync());
        Assert.That(refused!.IsForeignKeyViolation(), Is.True);
    }

    private async Task<bool> isUniqueViolation(Thing thing) => (await errorOf(thing)).IsUniqueViolation();

    private async Task<Exception> errorOf(Thing thing)
    {
        await using var db = open();
        db.Add(thing);
        return (await Assert.CatchAsync<DbUpdateException>(() => db.SaveChangesAsync()))!;
    }

    private ThingContext open()
    {
        var builder = new DbContextOptionsBuilder();
        _database.Configure(builder);
        return new ThingContext(builder.Options);
    }
}
