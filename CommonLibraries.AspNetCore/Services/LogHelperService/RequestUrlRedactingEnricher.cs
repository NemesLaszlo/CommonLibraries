using CommonLibraries.AspNetCore.Filters;
using Serilog.Core;
using Serilog.Data;
using Serilog.Events;

namespace CommonLibraries.AspNetCore.Services.LogHelperService;

/// <summary>
/// Redacts credentials in the URLs of log lines that this library does not write itself, such as those of ASP.NET Core
/// about the start of a request or a redirect. Looks into lists and logged objects too.
/// </summary>
public sealed class RequestUrlRedactingEnricher : ILogEventEnricher
{
    private static readonly UrlRewriter rewriter = new();

    /// <inheritdoc />
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        List<LogEventProperty>? changes = null;
        foreach (var (name, value) in logEvent.Properties)
        {
            var redacted = rewriter.Rewrite(value);
            if (!ReferenceEquals(redacted, value))
                (changes ??= []).Add(new LogEventProperty(name, redacted));
        }
        foreach (var change in changes ?? [])
            logEvent.AddOrUpdateProperty(change);
    }

    // The base class visits what is inside a value, and keeps a value in which nothing changed.
    private sealed class UrlRewriter : LogEventPropertyValueRewriter<object?>
    {
        public LogEventPropertyValue Rewrite(LogEventPropertyValue value) => Visit(null, value);

        protected override LogEventPropertyValue VisitScalarValue(object? state, ScalarValue scalar)
        {
            var text = scalar.Value as string ?? (scalar.Value as Uri)?.OriginalString;
            var redacted = RequestUrlRedactor.RedactUrlsIn(text);
            return text == null || redacted == text ? scalar : new ScalarValue(redacted);
        }
    }
}
