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
    }

    private sealed class ThingContext(DbContextOptions options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<Thing>(thing =>
        {
            thing.Property(t => t.Name).HasMaxLength(50);
            thing.HasIndex(t => t.Name).IsUnique();
            thing.HasOne<Thing>().WithMany().HasForeignKey(t => t.OwnerId);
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
    public async Task A_foreign_key_does_not_count() =>
        Assert.That(await isUniqueViolation(new Thing { Name = "orphan", OwnerId = Guid.NewGuid() }), Is.False);

    private async Task<bool> isUniqueViolation(Thing thing)
    {
        await using var db = open();
        db.Add(thing);
        return (await Assert.CatchAsync<DbUpdateException>(() => db.SaveChangesAsync()))!.IsUniqueViolation();
    }

    private ThingContext open()
    {
        var builder = new DbContextOptionsBuilder();
        _database.Configure(builder);
        return new ThingContext(builder.Options);
    }
}
