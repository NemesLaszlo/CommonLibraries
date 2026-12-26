using CommonLibraries.AspNetCore.Filters;
using Serilog.Core;
using Serilog.Data;
using Serilog.Events;

namespace CommonLibraries.AspNetCore.Services.LogHelperService;

/// <summary>
/// Redacts credentials in the URLs of log lines that this library does not write itself, such as those of ASP.NET Core
/// about the start of a request or a redirect. Looks into lists and logged objects too. In the parts of a request, control
/// characters are encoded; every other text may have more than one line.
/// </summary>
public sealed class RequestUrlRedactingEnricher : ILogEventEnricher
{
    // The names that ASP.NET Core gives to them.
    private static readonly HashSet<string> requestParts = ["Method", "PathBase", "Path", "QueryString", "RequestPath", "ContentType"];

    private static readonly UrlRewriter rewriter = new();

    /// <inheritdoc />
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        List<LogEventProperty>? changes = null;
        foreach (var (name, value) in logEvent.Properties)
        {
            var redacted = rewriter.Rewrite(value, isRequestPart: requestParts.Contains(name));
            if (!ReferenceEquals(redacted, value))
                (changes ??= []).Add(new LogEventProperty(name, redacted));
        }
        foreach (var change in changes ?? [])
            logEvent.AddOrUpdateProperty(change);
    }

    // The base class visits what is inside a value, and keeps a value in which nothing changed.
    private sealed class UrlRewriter : LogEventPropertyValueRewriter<bool>
    {
        public LogEventPropertyValue Rewrite(LogEventPropertyValue value, bool isRequestPart) => Visit(isRequestPart, value);

        protected override LogEventPropertyValue VisitScalarValue(bool isRequestPart, ScalarValue scalar)
        {
            var text = scalar.Value as string ?? (scalar.Value as Uri)?.OriginalString;
            if (text == null)
                return scalar;
            var redacted = RequestUrlRedactor.RedactUrlsIn(isRequestPart ? RequestUrlRedactor.EncodeControlCharacters(text) : text);
            return redacted == text ? scalar : new ScalarValue(redacted);
        }
    }
}
