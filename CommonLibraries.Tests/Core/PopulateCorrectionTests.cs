using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonLibraries.Tests.Core;

/// <summary>Random rows for tables with check constraints, on each engine. The others than SQLite run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class PopulateCorrectionTests(DatabaseEngine engine)
{
    // Amounts in cents: SQLite keeps a decimal as text, and could not compare it with a sum.
    private class Purchase
    {
        public int Id { get; set; }

        public long Subtotal { get; set; }

        public long DeliveryPrice { get; set; }

        public long Total { get; set; }

        public long? Refunded { get; set; }

        public string Note { get; set; } = "";
    }

    private sealed class GiftPurchase : Purchase
    {
        public int Cards { get; set; }
    }

    private sealed class Uncorrected
    {
        public int Id { get; set; }

        public int Quantity { get; set; }
    }

    private sealed class ShopContext(DbContextOptions options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Purchase>(purchase =>
            {
                purchase.Property(p => p.Note).HasMaxLength(20);
                purchase.ToTable(t => t.HasCheckConstraint("CK_Total",
                    $"{quote("Total")} > 0 AND {quote("Total")} = {quote("Subtotal")} + {quote("DeliveryPrice")}"));
                purchase.ToTable(t => t.HasCheckConstraint("CK_Refunded", $"{quote("Refunded")} <= {quote("Total")}"));
                purchase.CorrectInPopulate(p =>
                {
                    p.Subtotal = Math.Max(p.Subtotal, 1);
                    p.Total = p.Subtotal + p.DeliveryPrice;
                    p.Refunded = p.Refunded == null ? null : Math.Min(p.Refunded.Value, p.Total);
                });
            });
            modelBuilder.Entity<GiftPurchase>(gift =>
            {
                gift.ToTable(t => t.HasCheckConstraint("CK_Cards", $"{quote("Cards")} BETWEEN 1 AND 9"));
                gift.CorrectInPopulate(g => g.Cards = 1 + g.Cards % 9);
            });
        }

        private string quote(string column) => Database.GetService<ISqlGenerationHelper>().DelimitIdentifier(column);
    }

    private sealed class UncorrectedContext(DbContextOptions options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<Uncorrected>()
            .ToTable(t => t.HasCheckConstraint("CK_Quantity", $"{Database.GetService<ISqlGenerationHelper>().DelimitIdentifier("Quantity")} < 0"));
    }

    private EngineDatabase _database = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public void Start() => _database = new EngineDatabase(engine);

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task Corrected_rows_satisfy_the_constraints_and_the_rest_stays_random()
    {
        await using var db = new ShopContext(options());
        await db.Database.EnsureCreatedAsync();
        await db.PopulateWithRandomData(200, 50, NullLogger.Instance, () => new ShopContext(options()));
        var purchases = await db.Set<Purchase>().AsNoTracking().ToArrayAsync();
        Assert.That(purchases.OfType<GiftPurchase>().Count(), Is.EqualTo(200));
        Assert.That(purchases, Has.Length.EqualTo(400));
        Assert.That(purchases.All(p => p.Total == p.Subtotal + p.DeliveryPrice && !(p.Refunded > p.Total)), Is.True);
        Assert.That(purchases.Select(p => p.Note).Distinct().Count(), Is.GreaterThan(50));
        Assert.That(purchases.Any(p => p.Refunded == null) && purchases.Any(p => p.Refunded != null), Is.True);
    }

    [Test]
    public async Task Without_a_correction_the_error_says_what_to_do()
    {
        await using var db = new UncorrectedContext(options());
        await db.Database.EnsureCreatedAsync();
        Assert.That(() => db.PopulateWithRandomData(5, 5, NullLogger.Instance, () => new UncorrectedContext(options())),
            Throws.InvalidOperationException.With.Message.Contains("CorrectInPopulate()"));
    }

    private DbContextOptions options()
    {
        var builder = new DbContextOptionsBuilder();
        _database.Configure(builder);
        return builder.Options;
    }
}
