using System.Security.Cryptography;
using System.Text;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Administration.Settings;
using CommonLibraries.Core.Helpers;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Configuration;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// Writes the log into files, from the first line of the start on, because a start that fails is what people look for. A folder that
/// cannot be written, or a full disk, never stops the application: it only loses lines here, and the console still has them.
/// </summary>
internal sealed class LogFileWriter : ILogEventSink, ILoggingFailureListener, IDisposable
{
    // Another process that hangs must not stop this one.
    private static readonly TimeSpan longestWait = TimeSpan.FromSeconds(2);

    private readonly LogFileSettings _settings;
    private readonly string _application;
    private readonly string _server;
    private readonly string _pattern;
    private readonly HourCounter _lost;
    private readonly Lock _lock = new();
    private ILogEventSink? _file;
    private Mutex? _turn;
    private TimeSpan _wait = longestWait;

    // Nothing here may ask for a logger, because the logger is what is being made.
    public LogFileWriter(LogFolder given, IOptions<LogFileSettings> settings, ApplicationName application, LogFileName names,
        ServerName server, IHostEnvironment host, TimeProvider clock)
    {
        _settings = settings.Value;
        _application = application.Value;
        _server = server.Value;
        _pattern = names.PatternOf(server.Value);
        _lost = new HourCounter(clock);
        if (!string.IsNullOrWhiteSpace(given.Path))
            Folder = Path.Combine(host.ContentRootPath, _settings.Folder is { Length: > 0 } own ? own : given.Path);
        Off = Folder == null ? LogFilesOff.NoFolder : _settings.Enabled ? LogFilesOff.NoStandardLogging : LogFilesOff.SwitchedOff;
    }

    /// <summary>The folder of the files, or null when the application gave none. It can have files also when this server writes none.</summary>
    public string? Folder { get; }

    /// <summary>Why this server writes no files; null when it does.</summary>
    public LogFilesOff? Off { get; private set; }

    /// <summary>What went wrong when the folder cannot be written.</summary>
    public Exception? Problem { get; private set; }

    /// <summary>How many entries of the last hour are in no file, for example because the disk was full.</summary>
    public long LostInLastHour() => _lost.Total();

    /// <summary>Opens the file, when there is to be one. Called when the logger is made.</summary>
    public ILogEventSink Open()
    {
        if (Off != LogFilesOff.NoStandardLogging)
            return this;
        ILogEventSink? file = null;
        try
        {
            tryFolder(Folder!);
            _turn = turnOf(Path.Combine(Folder!, _pattern));
            file = LoggerSinkConfiguration.CreateSink(to => to.File(new LogLineFormat(), Path.Combine(Folder!, _pattern),
                fileSizeLimitBytes: SizeHelper.GetSize(_settings.MaxFileSize), rollOnFileSizeLimit: true, rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: _settings.MaxFiles, retainedFileTimeLimit: _settings.KeepFor, shared: true));
            (file as ISetLoggingFailureListener)?.SetFailureListener(this);
            // Goes the whole way that later entries go. Without this, nobody would notice that they get lost.
            write(file, _turn, firstEntry());
            if (LostInLastHour() > 0)
                throw new IOException("The log file cannot be opened, or another process does not let go of it.");
            _file = file;
            Off = null;
        }
        catch (Exception ex)
        {
            (file as IDisposable)?.Dispose();
            _turn?.Dispose();
            Problem = ex;
            Off = LogFilesOff.CannotWrite;
        }
        return this;
    }

    public void Emit(LogEvent logEvent)
    {
        try
        {
            // The threads of this process wait here as long as it takes. Only the wait for another process has an end.
            lock (_lock)
                if (_file != null && _turn != null)
                    write(_file, _turn, logEvent);
        }
        catch (Exception)
        {
            _lost.Add(1);
        }
    }

    // Serilog tries to open a file only every 30 minutes when it failed once, and hands the entries in between over here.
    public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events,
        Exception? exception) => _lost.Add(events?.Count ?? 0);

    public void Dispose()
    {
        lock (_lock)
        {
            (_file as IDisposable)?.Dispose();
            _turn?.Dispose();
            _file = null;
        }
    }

    private void write(ILogEventSink file, Mutex turn, LogEvent logEvent)
    {
        try
        {
            if (!turn.WaitOne(_wait))
            {
                // Waiting again for every entry would make the application slow.
                _wait = TimeSpan.Zero;
                _lost.Add(1);
                return;
            }
        }
        catch (AbandonedMutexException)
        {
            // The other process ended while it was writing. It is this one's turn now.
        }
        _wait = longestWait;
        try
        {
            file.Emit(logEvent);
        }
        finally
        {
            turn.ReleaseMutex();
        }
    }

    /// <summary>
    /// Lets the processes that write one file take turns. Serilog does this only within a session, and a service has a session of its own:
    /// the old and the new process of a restart would write over each other.
    /// </summary>
    private static Mutex turnOf(string file) => new(
        $"CommonLibraries-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(file.ToUpperInvariant())))}",
        new NamedWaitHandleOptions { CurrentSessionOnly = false, CurrentUserOnly = false });

    /// <summary>Serilog does not tell why it cannot open a file. This throws the reason.</summary>
    private static void tryFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        using var file = File.Create(Path.Combine(folder, $"{Guid.NewGuid():N}.tmp"), 1, FileOptions.DeleteOnClose);
        file.WriteByte(0);
    }

    private LogEvent firstEntry() => new(DateTimeOffset.UtcNow, LogEventLevel.Information, null,
        new MessageTemplateParser().Parse("The log of {Application} on {Server} starts"),
        [new LogEventProperty("Application", new ScalarValue(_application)), new LogEventProperty("Server", new ScalarValue(_server))]);
}
