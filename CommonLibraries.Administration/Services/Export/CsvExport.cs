using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace CommonLibraries.Administration.Services.Export;

/// <summary>Answers a request with a CSV file to download.</summary>
internal static class CsvExport
{
    /// <summary>
    /// Sends each row soon after it is read, so the memory does not grow with the file. When reading fails later on, the connection ends
    /// before the file does, and the browser reports a failed download instead of keeping a part as if it were everything.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="name">The name of the file without the time and <c>.csv</c>.</param>
    /// <param name="at">The time for the name.</param>
    /// <param name="separator">What stands between two values.</param>
    /// <param name="columns">The first line.</param>
    /// <param name="rows">What to write.</param>
    /// <param name="cells">The values of a row, in the order of the columns.</param>
    /// <param name="cancelToken">Cancelled when the caller has left.</param>
    public static async Task WriteCsvAsync<TRow>(this HttpResponse response, string name, DateTimeOffset at, CsvSeparator separator,
        IEnumerable<string> columns, IAsyncEnumerable<TRow> rows, Func<TRow, IEnumerable<object?>> cells, CancellationToken cancelToken)
    {
        await using var reader = rows.GetAsyncEnumerator(cancelToken);
        // The query runs here, before anything is sent, so when it fails the caller still gets an error.
        var hasRow = await reader.MoveNextAsync();
        response.ContentType = "text/csv; charset=utf-8";
        response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
        {
            FileName = $"{name}-{at.UtcDateTime:yyyy-MM-dd-HHmmss}.csv"
        }.ToString();
        await using var csv = new CsvWriter(response.Body, separator);
        await csv.WriteLineAsync(columns, cancelToken);
        for (; hasRow; hasRow = await reader.MoveNextAsync())
            await csv.WriteLineAsync(cells(reader.Current), cancelToken);
    }
}
