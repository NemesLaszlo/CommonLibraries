using Microsoft.Extensions.Primitives;

namespace CommonLibraries.AspNetCore.Filters;

/// <summary>Formats request headers for a log, with the values that hold credentials replaced.</summary>
public static class RequestHeaderRedactor
{
    /// <summary>What is written in place of a credential.</summary>
    public const string RedactedValue = "***";

    /// <summary>True when the header holds a credential, judged by its name.</summary>
    public static bool IsSensitive(string headerName) => CredentialNameRules.IsCredential(headerName);

    /// <summary>
    /// The value, or <see cref="RedactedValue"/>. A URL in the value, as in <c>Referer</c>, loses its credentials only.
    /// Control characters are encoded: a line break could otherwise write a line of its own into the log.
    /// </summary>
    public static string FormatValue(string headerName, StringValues value) =>
        IsSensitive(headerName) ? RedactedValue : RequestUrlRedactor.RedactUrlsIn(RequestUrlRedactor.EncodeControlCharacters(value.ToString()));

    /// <summary>One "Name=value" line for each header.</summary>
    public static string Format(IEnumerable<KeyValuePair<string, StringValues>> headers) =>
        string.Join("\n", headers.Select(header =>
            $"{RequestUrlRedactor.EncodeControlCharacters(header.Key)}={FormatValue(header.Key, header.Value)}"));
}
