using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonLibraries.Tests.Core;

public class ModelOrderAndPopulateTests
{
    private sealed class Chicken
    {
        public int Id { get; set; }

        public int EggId { get; set; }

        public Egg? Egg { get; set; }
    }

    private sealed class Egg
    {
        public int Id { get; set; }

        public int ChickenId { get; set; }

        public Chicken? Chicken { get; set; }
    }

    private sealed class CircularContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseSqlite("Data Source=:memory:");

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Chicken>().HasOne(c => c.Egg).WithMany().HasForeignKey(c => c.EggId);
            modelBuilder.Entity<Egg>().HasOne(e => e.Chicken).WithMany().HasForeignKey(e => e.ChickenId);
        }
    }

    private sealed class Folder
    {
        public int Id { get; set; }

        public int? ParentId { get; set; }

        public Folder? Parent { get; set; }

        public string Name { get; set; } = "";
    }

    private sealed class FolderContext(DbContextOptions options) : DbContext(options)
    {
        public DbSet<Folder> Folders => Set<Folder>();
    }

    private sealed class Session
    {
        public int Id { get; set; }
    }

    private sealed class SessionContext(DbContextOptions<SessionContext> options) : DbContext(options)
    {
        public DbSet<Folder> Folders => Set<Folder>();

        public DbSet<Session> Sessions => Set<Session>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<Session>().LeaveOutOfPopulate();
    }

    [Test]
    public void Entities_come_after_those_they_refer_to()
    {
        using var library = new SqliteLibrary();
        using var db = library.CreateContext();
        var order = db.Model.GetModelsInOrderOfSafeCreation().Select(e => e.ClrType.Name).ToList();
        Assert.That(order, Has.Count.EqualTo(4));
        Assert.That(order.IndexOf(nameof(Author)), Is.LessThan(order.IndexOf(nameof(Book))));
        Assert.That(order.IndexOf(nameof(Book)), Is.LessThan(order.IndexOf(nameof(Loan))));

        var groups = db.Model.GetModelsInOrderOfParallelSafeCreation().Select(g => g.Select(e => e.ClrType.Name).Order().ToArray()).ToArray();
        Assert.That(groups, Is.EqualTo(new string[][] { ["Author", "LongPollingJobInfo"], ["Book"], ["Loan"] }));

        var dependencies = db.Model.FindEntityType(typeof(Loan))!.GetModelDependencies().Select(e => e.ClrType.Name);
        Assert.That(dependencies, Is.EquivalentTo(["Author", "Book"]));
    }

    [Test]
    public void A_circle_is_reported_with_its_entities()
    {
        using var db = new CircularContext();
        Assert.That(() => db.Model.GetModelsInOrderOfSafeCreation(),
            Throws.InvalidOperationException.With.Message.Contains("Chicken").And.Message.Contains("Egg"));
    }

    [Test]
    public async Task Populate_fills_every_table()
    {
        using var library = new SqliteLibrary();
        await using var db = library.CreateContext();
        await db.Populate(1500, 10, NullLogger.Instance);
        Assert.Multiple(() =>
        {
            Assert.That(db.Authors.Count(), Is.EqualTo(1500));
            Assert.That(db.Books.Select(b => b.Isbn).Distinct().Count(), Is.EqualTo(1500));
            Assert.That(db.Books.Select(b => b.AuthorId).Distinct().Count(), Is.GreaterThan(100), "authors in use");
            Assert.That(db.Loans.Count(), Is.EqualTo(1500));
            Assert.That(db.Books.Any(b => b.Genre == null) && db.Books.Any(b => b.Genre != null));
        });
    }

    [Test]
    public async Task Populate_works_when_an_entity_refers_to_itself()
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FolderContext>().UseSqlite(connection).Options;
        await using var db = new FolderContext(options);
        await db.Database.EnsureCreatedAsync();
        await db.PopulateWithRandomData(50, 10, NullLogger.Instance, () => new FolderContext(options));
        Assert.That(await db.Folders.CountAsync(), Is.EqualTo(50));
    }

    [Test]
    public async Task Populate_leaves_out_the_entities_that_say_so()
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SessionContext>().UseSqlite(connection).Options;
        await using var db = new SessionContext(options);
        await db.Database.EnsureCreatedAsync();
        await db.PopulateWithRandomData(20, 10, NullLogger.Instance, () => new SessionContext(options));
        Assert.That(await db.Folders.CountAsync(), Is.EqualTo(20));
        Assert.That(await db.Sessions.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Populate_adds_to_existing_rows()
    {
        using var library = new SqliteLibrary();
        await using var db = library.CreateContext();
        await db.Populate(20, 5, NullLogger.Instance);
        await db.Populate(20, 5, NullLogger.Instance);
        Assert.That(await db.Books.CountAsync(), Is.EqualTo(40));
    }
}
