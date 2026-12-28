using System.Text;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// Reads a log file line by line in a fixed amount of memory, also when a line has no end. Stops at the length that the file has now, so
/// it does not run after a server that writes.
/// </summary>
internal sealed class LogLineReader(FileStream file)
{
    /// <summary>The most characters of a part.</summary>
    public const int MaxLength = 64 * 1024;

    private static readonly char[] spaces = [' ', '\t'];

    private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
    private readonly byte[] _bytes = new byte[32 * 1024];
    // One more than a part has, because the end of a character that was cut in two can come with the next bytes.
    private readonly char[] _buffer = new char[MaxLength + 1];
    private long _unread = file.Length;
    private int _start;
    private int _end;
    private bool _isStart = true;

    /// <summary>The next line, or null at the end of the file.</summary>
    public async ValueTask<LogLine?> ReadAsync(CancellationToken cancelToken)
    {
        var searched = _start;
        while (true)
        {
            var found = _buffer.AsSpan(searched, _end - searched).IndexOf('\n');
            if (found >= 0)
                return take(searched + found - _start, isEnd: true);
            if (_end - _start >= MaxLength)
                return take(lengthOfPart(), isEnd: false);
            _buffer.AsSpan(_start, _end - _start).CopyTo(_buffer);
            (_start, _end) = (0, _end - _start);
            searched = _end;
            var count = await file.ReadAsync(_bytes.AsMemory(0, (int)Math.Min(_unread, Math.Min(_bytes.Length, MaxLength - _end))), cancelToken);
            if (count == 0)
                return _end == 0 ? null : take(_end, isEnd: false);
            _unread -= count;
            _end += _decoder.GetChars(_bytes, 0, count, _buffer, _end);
        }
    }

    private LogLine take(int length, bool isEnd)
    {
        var line = new LogLine(new string(_buffer, _start, length), _isStart, isEnd);
        _start += isEnd ? length + 1 : length;
        _isStart = isEnd;
        return line;
    }

    // Behind a space, because an address has none: a credential in it stays in one part and is recognized.
    private int lengthOfPart() => _buffer.AsSpan(_start, MaxLength).LastIndexOfAny(spaces) is >= 0 and var space ? space + 1 : MaxLength;
}
