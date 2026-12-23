using CommonLibraries.AspNetCore.LongPollingJobs;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CommonLibraries.Tests.Infrastructure;

public enum Genre
{
    Novel,
    Poetry,
    Science
}

public class Author : DbModel<Author>, IDomainClass
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public DateOnly? Born { get; set; }

    protected override void OnModelCreating(EntityTypeBuilder<Author> builder) => builder.Property(a => a.Name).HasMaxLength(20);
}

public class Book : DbModel<Book>, IDomainClass
{
    public Guid Id { get; set; }

    public string Isbn { get; set; } = "";

    public Guid AuthorId { get; set; }

    public Author? Author { get; set; }

    public Genre? Genre { get; set; }

    public decimal Price { get; set; }

    public short Pages { get; set; }

    public DateTime Published { get; set; }

    protected override void OnModelCreating(EntityTypeBuilder<Book> builder)
    {
        builder.Property(b => b.Isbn).HasMaxLength(13);
        builder.HasIndex(b => b.Isbn).IsUnique();
        builder.Property(b => b.Price).HasPrecision(10, 2);
    }
}

/// <summary>A join table: both columns are key and reference.</summary>
public class Loan : DbModel<Loan>
{
    public Guid BookId { get; set; }

    public Guid AuthorId { get; set; }

    protected override void OnModelCreating(EntityTypeBuilder<Loan> builder)
    {
        builder.HasKey(l => new { l.BookId, l.AuthorId });
        builder.HasOne<Book>().WithMany().HasForeignKey(l => l.BookId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Author>().WithMany().HasForeignKey(l => l.AuthorId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class LibraryDbContext(DbContextOptions<LibraryDbContext> options) : AppDbContext(options), ILongPollingJobsDbContext
{
    public DbSet<Author> Authors => Set<Author>();

    public DbSet<Book> Books => Set<Book>();

    public DbSet<Loan> Loans => Set<Loan>();

    public DbSet<LongPollingJobInfo> LongPollingJobs => Set<LongPollingJobInfo>();

    /// <summary>Settings that every test needs, whatever the database.</summary>
    public static void Configure(DbContextOptionsBuilder options) =>
        // One migration without a snapshot serves every database engine here, so EF Core cannot compare the model.
        options.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
}

[DbContext(typeof(LibraryDbContext))]
[Migration("20260101000000_Books")]
public class BooksMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("Authors", t => new
        {
            Id = t.Column<Guid>(),
            Name = t.Column<string>(maxLength: 20),
            Born = t.Column<DateOnly>(nullable: true)
        }, constraints: t => t.PrimaryKey("PK_Authors", a => a.Id));
        migrationBuilder.CreateTable("Books", t => new
        {
            Id = t.Column<Guid>(),
            Isbn = t.Column<string>(maxLength: 13),
            AuthorId = t.Column<Guid>(),
            Genre = t.Column<int>(nullable: true),
            Price = t.Column<decimal>(precision: 10, scale: 2),
            Pages = t.Column<short>(),
            Published = t.Column<DateTime>()
        }, constraints: t =>
        {
            t.PrimaryKey("PK_Books", b => b.Id);
            t.ForeignKey("FK_Books_Authors", b => b.AuthorId, "Authors", "Id");
        });
        migrationBuilder.CreateIndex("IX_Books_Isbn", "Books", "Isbn", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("Books");
        migrationBuilder.DropTable("Authors");
    }
}

[DbContext(typeof(LibraryDbContext))]
[Migration("20260201000000_LoansAndJobs")]
public class LoansAndJobsMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("Loans", t => new { BookId = t.Column<Guid>(), AuthorId = t.Column<Guid>() }, constraints: t =>
        {
            t.PrimaryKey("PK_Loans", l => new { l.BookId, l.AuthorId });
            t.ForeignKey("FK_Loans_Books", l => l.BookId, "Books", "Id");
            t.ForeignKey("FK_Loans_Authors", l => l.AuthorId, "Authors", "Id");
        });
        migrationBuilder.CreateTable("LongPollingJobs", t => new
        {
            Id = t.Column<Guid>(),
            JobName = t.Column<string>(maxLength: 200, nullable: true),
            Status = t.Column<int>(),
            InstanceId = t.Column<string>(maxLength: 100, nullable: true),
            ContextJson = t.Column<string>(nullable: true),
            Started = t.Column<DateTime>(),
            Ended = t.Column<DateTime>(nullable: true),
            ProgressJson = t.Column<string>(nullable: true),
            ContentJson = t.Column<string>(nullable: true)
        }, constraints: t => t.PrimaryKey("PK_LongPollingJobs", j => j.Id));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("LongPollingJobs");
        migrationBuilder.DropTable("Loans");
    }
}

/// <summary>An SQLite database in memory that lives as long as this object.</summary>
internal sealed class SqliteLibrary : IDisposable
{
    private readonly SqliteConnection _keepAlive;

    public SqliteLibrary(bool migrate = true)
    {
        ConnectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        _keepAlive = new SqliteConnection(ConnectionString);
        _keepAlive.Open();
        if (!migrate)
            return;
        using var db = CreateContext();
        db.Database.Migrate();
    }

    public string ConnectionString { get; }

    public LibraryDbContext CreateContext() => new(Options(ConnectionString));

    public void Dispose() => _keepAlive.Dispose();

    public static DbContextOptions<LibraryDbContext> Options(string connectionString)
    {
        var options = new DbContextOptionsBuilder<LibraryDbContext>().UseSqlite(connectionString);
        LibraryDbContext.Configure(options);
        return options.Options;
    }
}
