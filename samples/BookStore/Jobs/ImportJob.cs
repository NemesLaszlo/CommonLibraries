using System.ComponentModel.DataAnnotations;
using BookStore.Database;
using CommonLibraries.AspNetCore.LongPollingJobs;

namespace BookStore.Jobs;

public record ImportInput([Range(1, 10_000)] int Count);

public record ImportProgress(int Done, int Total);

public record ImportResult(int Imported);

/// <summary>Creates made-up books, slowly enough to watch the progress.</summary>
public class ImportJob(BookStoreDbContext db) : Job<ErrorCode, ImportInput, ImportProgress, ImportResult>
{
    private const int BatchSize = 25;

    protected override async Task<ImportResult> Work(ImportInput context, CancellationToken cancelToken)
    {
        var done = 0;
        while (done < context.Count)
        {
            var size = Math.Min(BatchSize, context.Count - done);
            for (var i = 0; i < size; i++)
                db.Books.Add(new Book
                {
                    Isbn = Guid.NewGuid().ToString("N")[..13],
                    Title = $"Imported book {done + i + 1}",
                    Author = $"Author {Random.Shared.Next(1, 20)}",
                    Year = Random.Shared.Next(1950, 2026)
                });
            await db.SaveChangesAsync(cancelToken);
            db.ChangeTracker.Clear();
            done += size;
            await ReportProgress(new ImportProgress(done, context.Count));
            await Task.Delay(200, cancelToken);
        }
        return new ImportResult(done);
    }
}
