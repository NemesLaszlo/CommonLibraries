using CommonLibraries;
using CommonLibraries.AspNetCore.LongPollingJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookStore.Database;

/// <summary>The engines this sample supports. An application with several has one set of migrations for each.</summary>
public enum DbType
{
    Sqlite
}

/// <summary>A book as it is stored. The configuration of the table is next to its properties.</summary>
public class Book : DbModel<Book>, IDomainClass
{
    public int Id { get; set; }

    public string Isbn { get; set; } = "";

    public string Title { get; set; } = "";

    public string Author { get; set; } = "";

    public int Year { get; set; }

    protected override void OnModelCreating(EntityTypeBuilder<Book> builder)
    {
        builder.Property(b => b.Isbn).HasMaxLength(13);
        builder.Property(b => b.Title).HasMaxLength(200);
        builder.Property(b => b.Author).HasMaxLength(100);
        builder.HasIndex(b => b.Isbn).IsUnique();
    }
}

public class BookStoreDbContext(DbContextOptions<BookStoreDbContext> options) : AppDbContext(options), ILongPollingJobsDbContext
{
    public DbSet<Book> Books => Set<Book>();

    public DbSet<LongPollingJobInfo> LongPollingJobs => Set<LongPollingJobInfo>();
}
