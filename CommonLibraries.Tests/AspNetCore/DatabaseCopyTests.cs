using CommonLibraries.AspNetCore.Cli;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonLibraries.Tests.AspNetCore;

/// <summary>Models that are hard to copy, clear or fill.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class DatabaseCopyTests : IDisposable
{
    public enum Engine
    {
        Sqlite
    }

    public class Category
    {
        public Guid Id { get; set; }

        public Guid? ParentId { get; set; }

        public Category? Parent { get; set; }
    }

    public class Kennel
    {
        public Guid Id { get; set; }
    }

    public class Animal
    {
        public Guid Id { get; set; }
    }

    public class Dog : Animal
    {
        public Guid KennelId { get; set; }

        public Kennel? Kennel { get; set; }

        public Guid? MotherId { get; set; }

        public Dog? Mother { get; set; }
    }

    public class Preference
    {
        public Guid Id { get; set; }

        public int Retries { get; set; }

        public string? Label { get; set; }

        public bool Enabled { get; set; }
    }

    public class Order
    {
        public Guid Id { get; set; }

        public Limits Limits { get; set; } = new();
    }

    public class Limits
    {
        public int Retries { get; set; }
    }

    public class NestedDbContext(DbContextOptions<NestedDbContext> options, bool owned) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            if (owned)
                modelBuilder.Entity<Order>().OwnsOne(o => o.Limits, l => l.Property(e => e.Retries).HasDefaultValue(3));
            else
                modelBuilder.Entity<Order>().ComplexProperty(o => o.Limits, l => l.Property(e => e.Retries).HasDefaultValue(3));
            base.OnModelCreating(modelBuilder);
        }
    }

    public class HardDbContext(DbContextOptions<HardDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Animal>();
            modelBuilder.Entity<Dog>();
            modelBuilder.Entity<Category>();
            modelBuilder.Entity<Preference>(p =>
            {
                p.Property(e => e.Retries).HasDefaultValue(3);
                p.Property(e => e.Label).HasDefaultValue("none");
                p.Property(e => e.Enabled).HasDefaultValue(true);
            });
            base.OnModelCreating(modelBuilder);
        }
    }

    public class SplitDbContext(DbContextOptions<SplitDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Animal>().UseTptMappingStrategy();
            modelBuilder.Entity<Dog>();
            base.OnModelCreating(modelBuilder);
        }
    }

    private readonly TestLog _log = new();
    private readonly List<SqliteConnection> _keepAlive = [];
    private readonly string _own;
    private readonly string _other;

    public DatabaseCopyTests()
    {
        _own = create();
        _other = create();
    }

    public void Dispose()
    {
        _keepAlive.ForEach(c => c.Dispose());
        _log.Dispose();
    }

    [Test]
    public async Task Rows_can_refer_to_later_rows_of_their_table()
    {
        // In the order of the keys, the parent of the first row is on the third page.
        var rows = Enumerable.Range(1, 2100).Select(i => new Category { Id = new Guid(i, 0, 0, new byte[8]) }).ToArray();
        await using (var source = await open(_own))
        {
            source.AddRange(rows);
            await source.SaveChangesAsync();
            rows[0].ParentId = rows[^1].Id;
            rows[1].ParentId = rows[0].Id;
            await source.SaveChangesAsync();
        }
        Assert.That(await run("copy", "--to-db-connection-string", _other, "--accept-data-loss"), Is.Zero, _log.Text);
        await using var target = await open(_other);
        Assert.That(await target.Set<Category>().CountAsync(), Is.EqualTo(2100));
        var parents = await target.Set<Category>().Where(c => c.ParentId != null).ToDictionaryAsync(c => c.Id, c => c.ParentId);
        Assert.That(parents, Is.EquivalentTo(new Dictionary<Guid, Guid?> { [rows[0].Id] = rows[^1].Id, [rows[1].Id] = rows[0].Id }));
    }

    [Test]
    public async Task References_of_derived_entities_count_for_the_order()
    {
        await using (var source = await open(_own))
        {
            source.AddRange(new Animal(), new Dog { Kennel = new Kennel() });
            await source.SaveChangesAsync();
        }
        Assert.That(await run("copy", "--to-db-connection-string", _other, "--accept-data-loss"), Is.Zero, _log.Text);
        await using (var target = await open(_other))
            Assert.That(await target.Set<Dog>().CountAsync(d => d.Kennel != null), Is.EqualTo(1));
        Assert.That(await run("clear", "--accept-data-loss"), Is.Zero, _log.Text);
    }

    [TestCase(0, "text", true)]
    [TestCase(5, null, true)]
    public async Task A_value_that_the_target_would_replace_stops_the_copy(int retries, string? label, bool enabled)
    {
        await using (var target = await open(_other))
        {
            target.Add(new Kennel());
            await target.SaveChangesAsync();
        }
        await using (var source = await open(_own))
        {
            var row = new Preference { Retries = 5, Label = "text", Enabled = enabled };
            source.Add(row);
            await source.SaveChangesAsync();
            (row.Retries, row.Label) = (retries, label);
            await source.SaveChangesAsync();
        }
        Assert.That(await run("copy", "--to-db-connection-string", _other, "--accept-data-loss"), Is.EqualTo(2));
        Assert.That(_log.Text, Does.Contain("Some rows have no value"));
        await using var untouched = await open(_other);
        Assert.That(await untouched.Set<Kennel>().CountAsync(), Is.EqualTo(1), "the target must keep its rows");
    }

    [Test]
    public async Task Other_values_are_copied_whatever_the_default([Values] bool enabled)
    {
        await using (var source = await open(_own))
        {
            source.Add(new Preference { Retries = 5, Label = "text", Enabled = enabled });
            await source.SaveChangesAsync();
        }
        Assert.That(await run("copy", "--to-db-connection-string", _other, "--accept-data-loss"), Is.Zero, _log.Text);
        await using var target = await open(_other);
        var copied = await target.Set<Preference>().SingleAsync();
        Assert.That((copied.Retries, copied.Label, copied.Enabled), Is.EqualTo((5, "text", enabled)));
    }

    [Test]
    public async Task The_own_database_is_recognised_behind_another_connection_string()
    {
        await using (var source = await open(_own))
        {
            source.Add(new Kennel());
            await source.SaveChangesAsync();
        }
        Assert.That(await run("copy", "--to-db-connection-string", _own + ";Foreign Keys=True", "--accept-data-loss"), Is.EqualTo(2));
        Assert.That(_log.Text, Does.Contain("the same database"));
        await using var untouched = await open(_own);
        Assert.That(await untouched.Set<Kennel>().CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task A_hierarchy_in_several_tables_can_be_cleared()
    {
        var options = new DbContextOptionsBuilder<SplitDbContext>().UseSqlite(create()).Options;
        await using var db = new SplitDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var (first, second) = (new Dog { Kennel = new Kennel() }, new Dog { Kennel = new Kennel() });
        db.AddRange(new Animal(), first, second);
        await db.SaveChangesAsync();
        (first.MotherId, second.MotherId) = (second.Id, first.Id);
        await db.SaveChangesAsync();
        Assert.That(await run(_ => new SplitDbContext(options), "clear", "--accept-data-loss"), Is.Zero, _log.Text);
        Assert.That((await db.Set<Animal>().CountAsync(), await db.Set<Kennel>().CountAsync()), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task A_default_inside_another_class_stops_the_copy([Values] bool owned)
    {
        // A cached model would be used for both cases.
        NestedDbContext open(string? connectionString) => new(new DbContextOptionsBuilder<NestedDbContext>()
            .UseSqlite(connectionString ?? _own).EnableServiceProviderCaching(false).Options, owned);
        Assert.That(await run(open, "copy", "--to-db-connection-string", _other, "--accept-data-loss"), Is.EqualTo(2));
        Assert.That(_log.Text, Does.Contain("Limits.Retries has a default in the database"));
    }

    [Test]
    public async Task Populate_keeps_the_types_of_a_hierarchy()
    {
        await using var db = await open(_own);
        await db.Populate(20, 5, NullLogger.Instance);
        Assert.That((await db.Set<Animal>().ToArrayAsync()).OfType<Dog>().Count(), Is.EqualTo(20));
    }

    private string create()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        _keepAlive.Add(connection);
        return connectionString;
    }

    private static HardDbContext context(string connectionString) =>
        new(new DbContextOptionsBuilder<HardDbContext>().UseSqlite(connectionString).Options);

    private static async Task<HardDbContext> open(string connectionString)
    {
        var db = context(connectionString);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private async Task<int> run(params string[] args)
    {
        await using (await open(_own))
        await using (await open(_other))
            return await run(info => context(info ?? _own), args);
    }

    private async Task<int> run(Func<string?, AppDbContext> getContext, params string[] args)
    {
        await using var services = new ServiceCollection().AddLogging(b => b.AddProvider(_log)).BuildServiceProvider();
        var command = CliHelper.Parse(["database", .. args], o => o.AddDatabaseCliOptions<Engine>((info, _) => getContext(info.ConnectionString)));
        return await command.CliAction!(services);
    }
}
