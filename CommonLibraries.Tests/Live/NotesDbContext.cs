using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CommonLibraries.Tests.Live;

public class Note
{
    public int Id { get; set; }

    public string Text { get; set; } = "";
}

/// <summary>Has migrations as "dotnet ef" writes them, with a snapshot of the model.</summary>
public class NotesDbContext(DbContextOptions<NotesDbContext> options) : AppDbContext(options)
{
    public DbSet<Note> Notes => Set<Note>();
}

public class NotesDbContextFactory : IDesignTimeDbContextFactory<NotesDbContext>
{
    public NotesDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<NotesDbContext>().UseNpgsql("Host=unused").Options);
}
