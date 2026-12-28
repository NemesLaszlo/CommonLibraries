using System.Globalization;
using CommonLibraries.Administration.Services.LogFiles;
using Serilog.Core;
using Serilog.Events;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>Remembers the log as it would be in a file.</summary>
internal sealed class TextSink : ILogEventSink
{
    private readonly Lock _lock = new();
    private readonly LogLineFormat _format = new();
    private string _text = "";

    public string Text => _text;

    /// <summary>The values of the last entry.</summary>
    public IReadOnlyDictionary<string, string> Properties { get; private set; } = new Dictionary<string, string>();

    public void Emit(LogEvent logEvent)
    {
        lock (_lock)
        {
            using var entry = new StringWriter(CultureInfo.InvariantCulture);
            _format.Format(logEvent, entry);
            _text += entry;
            Properties = logEvent.Properties.ToDictionary(p => p.Key, p => p.Value.ToString());
        }
    }
}
