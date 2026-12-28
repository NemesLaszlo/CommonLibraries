using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Administration.Services.ApiErrors;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.ApiErrors;

internal static class StoredErrors
{
    /// <summary>All stored errors, after those have arrived that were caused before this call.</summary>
    public static async Task<ApiError[]> StoredErrorsAsync(this WebApplication app, AdministrationDatabase database)
    {
        // The writer keeps the order, so when this one is there, the others are too.
        var last = new ApiError { At = DateTime.UtcNow, Method = "TEST", Path = "/", Server = "test", RequestId = "test" };
        app.Services.GetRequiredService<ApiErrorQueue>().Add(last);
        await using var db = database.Open();
        for (var i = 0; !await db.ApiErrors.AnyAsync(e => e.Id == last.Id); i++)
        {
            Assert.That(i, Is.LessThan(300), "tenths of a second until the errors were stored");
            await Task.Delay(100);
        }
        return await db.ApiErrors.AsNoTracking().Where(e => e.Method != "TEST").OrderBy(e => e.At).ToArrayAsync();
    }
}
