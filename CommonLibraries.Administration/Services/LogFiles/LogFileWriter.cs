using System.Globalization;
using System.Text;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// Writes the log into files, from the first line of the start on, because a start that fails is what people look for. A folder that
/// cannot be written, or a full disk, never stops the application: it only loses lines here, and the console still has them.
/// </summary>
internal sealed class LogFileWriter : ILogEventSink, IDisposable
{
    // Another process that hangs must not stop this one.
    private static readonly TimeSpan longestWait = TimeSpan.FromSeconds(2);

    // A shared folder that is gone can take seconds to say so, and every entry would wait for that.
    private static readonly TimeSpan pauseAfterFailure = TimeSpan.FromMinutes(1);

    private readonly LogFileSettings _settings;
    private readonly string _application;
    private readonly string _server;
    private readonly LogFileName _names;
    private readonly TimeProvider _clock;
    private readonly HourCounter _lost;
    private readonly LogLineFormat _format = new();
    private readonly Lock _lock = new();
    private RollingLogFile? _file;
    private LogFileLock? _turns;
    private TimeSpan _wait = longestWait;
    private DateTimeOffset _pauseUntil;

    // Nothing here may ask for a logger, because the logger is what is being made.
    public LogFileWriter(LogFolder given, IOptions<LogFileSettings> settings, ApplicationName application, LogFileName names,
        ServerName server, IHostEnvironment host, TimeProvider clock)
    {
        _settings = settings.Value;
        _application = application.Value;
        _server = server.Value;
        _names = names;
        _clock = clock;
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

    /// <summary>
    /// True when two processes that write one file would write over each other, because they cannot take turns in this folder. A log with
    /// this risk is better than none.
    /// </summary>
    public bool HasNoTurns { get; private set; }

    /// <summary>How many entries of the last hour are in no file, for example because the disk was full.</summary>
    public long LostInLastHour() => _lost.Total();

    /// <summary>Opens the file, when there is to be one. Called when the logger is made.</summary>
    public ILogEventSink Open()
    {
        if (Off != LogFilesOff.NoStandardLogging)
            return this;
        try
        {
            Directory.CreateDirectory(Folder!);
            var turns = new LogFileLock(Path.Combine(Folder!, _names.LockOf(_server)));
            HasNoTurns = !turns.Works(longestWait);
            if (HasNoTurns)
                turns.Dispose();
            else
                _turns = turns;
            _file = new RollingLogFile(Folder!, _server, _names, _settings, _clock);
            // Tells whether a file can be written.
            write(_file, textOf(firstEntry()));
            Off = null;
        }
        catch (Exception ex)
        {
            _file = null;
            _turns?.Dispose();
            HasNoTurns = false;
            Problem = ex;
            Off = LogFilesOff.CannotWrite;
        }
        return this;
    }

    public void Emit(LogEvent logEvent)
    {
        if (Off != null)
            return;
        try
        {
            // Before the lock, so that a value whose text takes long to make stops only the thread that logs it.
            var text = textOf(logEvent);
            // The threads of this process wait here as long as it takes. Only the wait for another process has an end.
            lock (_lock)
                if (_file != null)
                    write(_file, text);
        }
        catch (Exception)
        {
            _lost.Add(1);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _file?.Dispose();
            _file = null;
            _turns?.Dispose();
        }
    }

    private void write(RollingLogFile file, byte[] entry)
    {
        if (_clock.GetUtcNow() < _pauseUntil)
        {
            _lost.Add(1);
            return;
        }
        try
        {
            using var turn = _turns?.TryTake(_wait);
            if (_turns != null && turn == null)
            {
                // Waiting again for every entry would make the application slow.
                _wait = TimeSpan.Zero;
                _lost.Add(1);
                return;
            }
            _wait = longestWait;
            file.Write(entry);
        }
        catch (Exception)
        {
            _pauseUntil = _clock.GetUtcNow() + pauseAfterFailure;
            throw;
        }
    }

    private byte[] textOf(LogEvent logEvent)
    {
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        _format.Format(logEvent, text);
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private LogEvent firstEntry() => new(DateTimeOffset.UtcNow, LogEventLevel.Information, null,
        new MessageTemplateParser().Parse("The log of {Application} on {Server} starts"),
        [new LogEventProperty("Application", new ScalarValue(_application)), new LogEventProperty("Server", new ScalarValue(_server))]);
}
