using System.Text;
using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Models.LogFiles.DTOs;
using CommonLibraries.AspNetCore.Filters;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>Searches the entries of a request, from the newest file backwards, for a limited time.</summary>
internal sealed class LogFileSearch(TimeProvider clock)
{
    public const int MaxEntries = 2000;
    public const int MaxTextLength = 8000;
    public static readonly TimeSpan MaxTime = TimeSpan.FromSeconds(20);

    private readonly long _started = clock.GetTimestamp();
    private readonly List<LogEntryDTO> _entries = [];
    private readonly List<string> _files = [];
    private readonly StringBuilder _text = new();
    private LogLineHead? _current;

    /// <summary>The entries, the oldest first.</summary>
    public IReadOnlyList<LogEntryDTO> Entries => [.. _entries.OrderBy(e => e.At)];

    /// <summary>The names of the files that were read, the newest first.</summary>
    public IReadOnlyList<string> Files => _files;

    /// <summary>True when something that was found is not in <see cref="Entries"/>.</summary>
    public bool IsCut { get; private set; }

    /// <summary>What is older was not searched, because the time was over. Null when it was not.</summary>
    public DateTime? SearchedBackTo { get; private set; }

    /// <summary>
    /// Reads until it has found the request, and then one more file of that server, because a request can go on when the next file starts.
    /// </summary>
    /// <param name="requestId">The id as it is in a file.</param>
    /// <param name="files">The files, the newest first.</param>
    /// <param name="cancelToken">Cancelled when the caller has left.</param>
    public async Task FindAsync(string requestId, IEnumerable<LogFile> files, CancellationToken cancelToken)
    {
        string? foundOn = null;
        foreach (var file in files.Where(f => foundOn == null || f.Server == foundOn))
        {
            await using var stream = LogFileStore.Open(file);
            if (stream == null)
                continue;
            _files.Add(file.Name);
            if (!await readAsync(requestId, file, stream, cancelToken) || foundOn != null)
                return;
            foundOn = _entries.Count > 0 ? file.Server : null;
        }
    }

    /// <returns>False when the search ended before the file did.</returns>
    private async Task<bool> readAsync(string requestId, LogFile file, FileStream stream, CancellationToken cancelToken)
    {
        var reader = new LogLineReader(stream);
        while (await reader.ReadAsync(cancelToken) is { } line)
        {
            if (line.IsStart && LogLineFormat.TryRead(line.Text, out var head))
            {
                finishEntry();
                if (head.RequestId == requestId)
                {
                    if (_entries.Count == MaxEntries)
                    {
                        IsCut = true;
                        return false;
                    }
                    _current = head;
                    append(head.Text);
                }
            }
            else if (_current != null)
                append(line.IsStart ? $"\n{withoutIndent(line.Text)}" : line.Text);
            if (clock.GetElapsedTime(_started) > MaxTime)
            {
                finishEntry();
                SearchedBackTo = file.Modified;
                return false;
            }
        }
        finishEntry();
        return true;
    }

    private static string withoutIndent(string line) =>
        line.StartsWith(LogLineFormat.Indent, StringComparison.Ordinal) ? line[LogLineFormat.Indent.Length..] : line;

    private void append(string text)
    {
        var room = MaxTextLength - _text.Length;
        IsCut |= text.Length > room;
        _text.Append(text.Cut(room));
    }

    private void finishEntry()
    {
        if (_current is not { } head)
            return;
        _entries.Add(new LogEntryDTO { At = head.At, Level = head.Level, Text = RequestUrlRedactor.RedactUrlsIn(_text.ToString()) });
        _text.Clear();
        _current = null;
    }
}
