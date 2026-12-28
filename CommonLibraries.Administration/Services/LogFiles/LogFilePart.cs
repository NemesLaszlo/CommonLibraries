using System.Text;
using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Models.LogFiles.DTOs;
using CommonLibraries.AspNetCore.Filters;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>Reads a part of a log file from its end towards its start.</summary>
internal static class LogFilePart
{
    /// <summary>The most bytes of a part.</summary>
    public const int MaxLength = 512 * 1024;

    /// <param name="file">The file.</param>
    /// <param name="stream">Its content.</param>
    /// <param name="before">Where the part ends, or null for the end of the file.</param>
    /// <param name="cancelToken">Cancelled when the caller has left.</param>
    public static async Task<LogFilePartDTO> ReadAsync(LogFile file, FileStream stream, long? before, CancellationToken cancelToken)
    {
        var size = stream.Length;
        var end = Math.Min(before ?? size, size);
        // One byte more in front tells whether a line starts exactly here.
        var from = Math.Max(0, end - MaxLength - 1);
        var bytes = new byte[end - from];
        stream.Position = from;
        var read = await stream.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, cancelToken);
        var count = lengthOfWholeCharacters(bytes.AsSpan(0, read));
        var (skipped, isCut) = from == 0 || count == 0 ? (0, false) : startOf(bytes.AsSpan(0, count));
        return new LogFilePartDTO
        {
            Name = file.Name,
            Size = size,
            Start = from + skipped,
            End = from + count,
            Text = RequestUrlRedactor.RedactUrlsIn(Encoding.UTF8.GetString(bytes, skipped, count - skipped)),
            Cut = isCut
        };
    }

    // The first line that starts here. When none does, the first word: an address has no space, so a credential in it is never cut in two.
    private static (int Start, bool IsCut) startOf(ReadOnlySpan<byte> bytes)
    {
        if (bytes[..^1].IndexOf((byte)'\n') is >= 0 and var line)
            return (line + 1, false);
        if (bytes[..^1].IndexOf((byte)' ') is >= 0 and var space)
            return (space + 1, true);
        var start = 1;
        while (start < bytes.Length && isInsideCharacter(bytes[start]))
            start++;
        return (start, true);
    }

    // A server that is just writing can have written half of a character.
    private static int lengthOfWholeCharacters(ReadOnlySpan<byte> bytes)
    {
        var last = bytes.Length - 1;
        while (last >= 0 && bytes.Length - last < 4 && isInsideCharacter(bytes[last]))
            last--;
        if (last < 0)
            return bytes.Length;
        var length = bytes[last] switch { >= 0xF0 => 4, >= 0xE0 => 3, >= 0xC0 => 2, _ => 1 };
        return last + length > bytes.Length ? last : bytes.Length;
    }

    private static bool isInsideCharacter(byte value) => (value & 0xC0) == 0x80;
}
