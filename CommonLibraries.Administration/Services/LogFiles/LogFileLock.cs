using System.Diagnostics;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// Lets the processes that write one log file take turns, with a file beside it that only one of them can lock. A named mutex of the
/// operating system does not do: on Linux, .NET keeps it in <c>/tmp/.dotnet</c>, which a container with a read-only disk cannot write and
/// which two containers do not share.
/// </summary>
internal sealed class LogFileLock(string path) : IDisposable
{
    // Windows: ERROR_LOCK_VIOLATION. Elsewhere the number of EWOULDBLOCK.
    private static readonly int taken = OperatingSystem.IsWindows() ? unchecked((int)0x80070021) : OperatingSystem.IsMacOS() ? 35 : 11;

    private FileStream? _file;

    /// <summary>
    /// False when there are no turns here: the file belongs to another account, or the file system has no locks, which .NET does not report.
    /// </summary>
    /// <param name="wait">How long another process may take before this is believed.</param>
    public bool Works(TimeSpan wait)
    {
        try
        {
            using var turn = TryTake(wait);
            using var other = new LogFileLock(path);
            using var second = turn == null ? null : other.TryTake(TimeSpan.Zero);
            return second == null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Takes the turn, which ends when the result is disposed or the process ends. Null when another one has it for longer.</summary>
    public IDisposable? TryTake(TimeSpan wait)
    {
        var start = Stopwatch.GetTimestamp();
        var pause = new SpinWait();
        while (true)
        {
            try
            {
                return take();
            }
            catch (IOException ex) when (ex.HResult == taken)
            {
                if (Stopwatch.GetElapsedTime(start) >= wait)
                    return null;
            }
            pause.SpinOnce();
        }
    }

    public void Dispose()
    {
        _file?.Dispose();
        _file = null;
    }

    private IDisposable take()
    {
        // The lock is a part of opening the file. That is quick on Linux.
        if (!OperatingSystem.IsWindows())
            return File.OpenHandle(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        // On Windows, opening a file for each entry takes 15 times as long as writing the entry. A lock in an open file does not.
        _file ??= new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite, 0);
        try
        {
            _file.Lock(0, 1);
        }
        catch (IOException ex) when (ex.HResult != taken)
        {
            // Of no use any more, for example because the network share was gone. The next turn opens it again.
            Dispose();
            throw;
        }
        return new Turn(this);
    }

    private sealed class Turn(LogFileLock owner) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                if (OperatingSystem.IsWindows())
                    owner._file?.Unlock(0, 1);
            }
            catch (IOException)
            {
                // Closing the file ends the turn too.
                owner.Dispose();
            }
        }
    }
}
