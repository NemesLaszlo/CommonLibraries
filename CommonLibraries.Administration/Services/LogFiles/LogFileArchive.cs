using System.IO.Compression;
using System.Text;
using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.AspNetCore.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>Answers a request with a ZIP file of log files.</summary>
internal static class LogFileArchive
{
    private const int BufferSize = 64 * 1024;

    /// <summary>
    /// Sends each file while it is read: the archive is nowhere in memory or on the disk. When reading fails later on, the connection
    /// ends before the archive does, and the browser reports a failed download.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="files">The files. One that the retention deletes in the meantime is left out.</param>
    /// <param name="at">The time for the name.</param>
    /// <param name="cancelToken">Cancelled when the caller has left.</param>
    public static async Task WriteLogFilesAsync(this HttpResponse response, IEnumerable<LogFile> files, DateTimeOffset at,
        CancellationToken cancelToken)
    {
        response.ContentType = "application/zip";
        response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
        {
            FileName = $"log-files-{at.UtcDateTime:yyyy-MM-dd-HHmmss}.zip"
        }.ToString();
        // .NET writes the last bytes of an entry synchronously, which the server refuses. They wait here for the next asynchronous write.
        var body = new BufferedStream(response.Body, BufferSize);
        await using (var archive = await ZipArchive.CreateAsync(body, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancelToken))
            foreach (var file in files)
                await addAsync(archive, file, cancelToken);
        await body.FlushAsync(cancelToken);
    }

    private static async Task addAsync(ZipArchive archive, LogFile file, CancellationToken cancelToken)
    {
        await using var stream = LogFileStore.Open(file);
        if (stream == null)
            return;
        var entry = archive.CreateEntry(file.Name, CompressionLevel.Fastest);
        entry.LastWriteTime = file.Modified;
        await using var output = new StreamWriter(await entry.OpenAsync(cancelToken), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        var reader = new LogLineReader(stream);
        // Redacted once more, as on the page: an earlier version may have written what this one hides.
        while (await reader.ReadAsync(cancelToken) is { } line)
        {
            await output.WriteAsync(RequestUrlRedactor.RedactUrlsIn(line.Text).AsMemory(), cancelToken);
            if (line.IsEnd)
                await output.WriteAsync("\n".AsMemory(), cancelToken);
        }
        // Empties the buffer, so there is room for those last bytes.
        await output.FlushAsync(cancelToken);
    }
}
