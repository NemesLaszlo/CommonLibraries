using CommonLibraries.Administration.Settings;
using CommonLibraries.Core.Helpers;
using Microsoft.Win32.SafeHandles;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// The log file of today, or the next one when it is full. Other processes may write it too, if each writes only when it is its turn. The
/// file of Serilog does not do for that: it needs a named mutex, see <see cref="LogFileLock"/>.
/// </summary>
internal sealed class RollingLogFile(string folder, string server, LogFileName names, LogFileSettings settings, TimeProvider clock) : IDisposable
{
    private readonly long _maxSize = SizeHelper.GetSize(settings.MaxFileSize);
    private SafeFileHandle? _file;
    private DateOnly _day;
    private int _number;

    /// <summary>Adds an entry to the end. When this fails, nothing of it is in the file, and the next call opens the file again.</summary>
    public void Write(ReadOnlySpan<byte> entry)
    {
        try
        {
            var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
            var file = _file != null && _day == today ? _file : open(today, filesOfServer().Where(f => f.Day == today).Max(f => (int?)f.Number) ?? 0);
            // Asked for each time, because another process may have written.
            long size;
            while ((size = RandomAccess.GetLength(file)) >= _maxSize)
                file = open(today, _number + 1);
            write(file, entry, size);
        }
        catch (Exception)
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _file?.Dispose();
        _file = null;
    }

    private static void write(SafeFileHandle file, ReadOnlySpan<byte> entry, long size)
    {
        try
        {
            RandomAccess.Write(file, entry, size);
        }
        catch (IOException)
        {
            // A disk that gets full takes a part of the entry. The next one would continue in its line.
            RandomAccess.SetLength(file, size);
            throw;
        }
    }

    private SafeFileHandle open(DateOnly day, int number)
    {
        Dispose();
        Directory.CreateDirectory(folder);
        _file = File.OpenHandle(Path.Combine(folder, names.NameOf(server, day, number)), FileMode.OpenOrCreate, FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete);
        (_day, _number) = (day, number);
        deleteOld();
        return _file;
    }

    private void deleteOld()
    {
        var oldest = _day.AddDays(-(int)settings.KeepFor.TotalDays);
        var before = filesOfServer().Where(f => (f.Day, f.Number).CompareTo((_day, _number)) < 0).OrderByDescending(f => (f.Day, f.Number));
        foreach (var (name, _, _) in before.Where((f, i) => i >= settings.MaxFiles - 1 || f.Day < oldest))
            try
            {
                File.Delete(Path.Combine(folder, name));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Somebody has it open. It goes with the next new file.
            }
    }

    private List<(string Name, DateOnly Day, int Number)> filesOfServer() => !Directory.Exists(folder) ? [] :
    [
        .. from file in new DirectoryInfo(folder).EnumerateFiles()
           let place = names.PlaceOf(file.Name, server)
           where place != null
           select (file.Name, place.Value.Day, place.Value.Number)
    ];
}
