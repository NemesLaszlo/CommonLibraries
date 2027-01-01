using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace CommonLibraries.Administration.Services.Export;

/// <summary>
/// Answers a request with a file to download. Each row is sent soon after it is read, so the memory does not grow with the file. When
/// reading fails later on, the connection ends before the file does, and the browser reports a failed download instead of keeping a part
/// as if it were everything.
/// </summary>
internal static class ExportResponse
{
    /// <param name="response">The response.</param>
    /// <param name="name">The name of the file without the time and <c>.csv</c>.</param>
    /// <param name="at">The time for the name.</param>
    /// <param name="separator">What stands between two values.</param>
    /// <param name="columns">The columns.</param>
    /// <param name="rows">What to write.</param>
    /// <param name="cancelToken">Cancelled when the caller has left.</param>
    public static async Task WriteCsvAsync<TRow>(this HttpResponse response, string name, DateTimeOffset at, CsvSeparator separator,
        IReadOnlyList<ExportColumn<TRow>> columns, IAsyncEnumerable<TRow> rows, CancellationToken cancelToken)
    {
        await using var reader = rows.GetAsyncEnumerator(cancelToken);
        // The query runs here, before anything is sent, so when it fails the caller still gets an error.
        var hasRow = await reader.MoveNextAsync();
        setFile(response, $"{name}-{at.UtcDateTime:yyyy-MM-dd-HHmmss}.csv", "text/csv; charset=utf-8");

        await using var csv = new CsvWriter(response.Body, separator);
        await csv.WriteLineAsync(columns.Select(c => c.Name), cancelToken);
        for (; hasRow; hasRow = await reader.MoveNextAsync())
            await csv.WriteLineAsync(columns.Select(c => c.Value(reader.Current)), cancelToken);
    }

    /// <param name="response">The response.</param>
    /// <param name="name">The name of the file without the time and <c>.xlsx</c>.</param>
    /// <param name="sheet">The name of the sheet.</param>
    /// <param name="at">The time for the name.</param>
    /// <param name="columns">The columns.</param>
    /// <param name="rows">What to write, at most <see cref="ExcelWriter.MaxRows"/>.</param>
    /// <param name="cancelToken">Cancelled when the caller has left.</param>
    public static async Task WriteExcelAsync<TRow>(this HttpResponse response, string name, string sheet, DateTimeOffset at,
        IReadOnlyList<ExportColumn<TRow>> columns, IAsyncEnumerable<TRow> rows, CancellationToken cancelToken)
    {
        await using var reader = rows.GetAsyncEnumerator(cancelToken);
        var hasRow = await reader.MoveNextAsync();
        setFile(response, $"{name}-{at.UtcDateTime:yyyy-MM-dd-HHmmss}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");

        var body = new AsyncOutput(response.Body, cancelToken);
        await using (var excel = new ExcelWriter(body))
        {
            await excel.WriteHeaderAsync(sheet, columns);
            for (; hasRow; hasRow = await reader.MoveNextAsync())
                await excel.WriteRowAsync(columns.Select(c => c.Value(reader.Current)));
        }
        // Only now, and not after a failure: without its last bytes, a spreadsheet does not open the file.
        await body.FlushAsync(cancelToken);
    }

    /// <summary>Refuses an Excel file with more rows than a sheet has, before anything is sent or written into the audit.</summary>
    public static void CheckFitsExcel(this IAdministrationErrors errors, int rows)
    {
        if (rows > ExcelWriter.MaxRows)
            throw errors.Create(AdministrationError.InvalidInput, string.Create(CultureInfo.InvariantCulture,
                $"An Excel file has room for {ExcelWriter.MaxRows:N0} rows, and these are {rows:N0}. Choose a shorter time, or export them as CSV."),
                new { rows, maxRows = ExcelWriter.MaxRows });
    }

    private static void setFile(HttpResponse response, string name, string contentType)
    {
        response.ContentType = contentType;
        response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = name }.ToString();
    }
}
