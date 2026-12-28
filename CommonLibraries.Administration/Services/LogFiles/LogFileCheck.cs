using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// Finds out at the start whether this server can write its log files, because Serilog says nothing when it cannot. Also keeps the name
/// of the server for this process: two that write one file would write over each other.
/// </summary>
internal sealed class LogFileCheck(LogFileTarget target, IServiceProvider services) : IDisposable
{
    // Windows: ERROR_SHARING_VIOLATION. Elsewhere the number of EWOULDBLOCK.
    private static readonly int taken = OperatingSystem.IsWindows() ? unchecked((int)0x80070020) : OperatingSystem.IsMacOS() ? 35 : 11;

    private FileStream? _name;

    /// <summary>Why this server writes no files; null when it does.</summary>
    public LogFilesOff? Off { get; private set; } = offOf(target, services);

    /// <summary>What went wrong when the folder cannot be written.</summary>
    public Exception? Problem { get; private set; }

    /// <summary>True when another process with the name of this server writes into the same folder.</summary>
    public bool IsNameTaken { get; private set; }

    /// <summary>Makes the folder when it is missing, and takes the name until this process ends.</summary>
    public void Run()
    {
        if (Off != null)
            return;
        try
        {
            Directory.CreateDirectory(target.Folder!);
            _name = new FileStream(target.NameFile!, new FileStreamOptions
            {
                Mode = FileMode.OpenOrCreate,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                Options = FileOptions.DeleteOnClose
            });
        }
        catch (IOException ex) when (ex.HResult == taken)
        {
            IsNameTaken = true;
        }
        catch (Exception ex)
        {
            Problem = ex;
            Off = LogFilesOff.CannotWrite;
        }
    }

    public void Dispose() => _name?.Dispose();

    private static LogFilesOff? offOf(LogFileTarget target, IServiceProvider services)
    {
        if (target.Folder == null)
            return LogFilesOff.NotConfigured;
        return services.GetService<ILogHelperService>() == null ? LogFilesOff.NoStandardLogging : null;
    }
}
