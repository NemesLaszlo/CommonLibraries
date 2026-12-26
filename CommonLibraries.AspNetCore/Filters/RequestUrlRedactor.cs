using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.AspNetCore.Filters;

/// <summary>
/// Formats a request URL for logging with the values of credential-bearing query parameters replaced by
/// <see cref="RedactedValue"/>, so a log never contains query-string tokens (access_token, refresh tokens,
/// link tokens, OAuth code / state, ...). Non-sensitive values stay readable.
/// </summary>
public static partial class RequestUrlRedactor
{
    /// <summary>What is written in place of a credential.</summary>
    public const string RedactedValue = RequestHeaderRedactor.RedactedValue;

    private static readonly char[] ParameterSeparators = ['&', ';'];

    // A parameter value can carry a whole URL (returnUrl=/cb?code=...), so nested parameters are inspected too.
    private static readonly char[] NestedUrlSeparators = ['?', '&', ';', '#'];
    private const int MaxDecodePasses = 3;

    /// <summary>True when the parameter holds a credential, judged by its name.</summary>
    public static bool IsSensitive(string parameterName) =>
        CredentialNameRules.IsCredential(parameterName);

    /// <summary>
    /// The URL of the request with the query redacted. The path stays encoded, and so do control characters in the query: a line
    /// break could otherwise write a line of its own into the log.
    /// </summary>
    public static string FormatForLog(HttpRequest request) =>
        EncodeControlCharacters(string.Concat(
            request.Scheme, "://", request.Host.Value,
            request.PathBase.ToUriComponent(), new PathString(RedactUrlsIn(RedactPathAndQuery(request.Path.Value))).ToUriComponent(),
            RedactQuery(request.QueryString.Value)));

    /// <summary>
    /// Redacts the query, the fragment and the password of every URL inside a text; the rest of the text stays.
    /// </summary>
    public static string RedactUrlsIn(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        if (text.Contains('='))
            text = Parameters().Replace(text, parameters => RedactQuery(parameters.Value));
        return text.Contains('@') ? Password().Replace(text, $"$1{RedactedValue}@") : text;
    }

    /// <summary>Redacts what follows the path of a URL: the query and the fragment.</summary>
    public static string RedactPathAndQuery(string? pathAndQuery)
    {
        if (string.IsNullOrEmpty(pathAndQuery))
            return string.Empty;

        var queryStart = pathAndQuery.IndexOfAny(['?', '#']);
        return queryStart < 0
            ? pathAndQuery
            : pathAndQuery[..queryStart] + RedactQuery(pathAndQuery[queryStart..]);
    }

    /// <summary>
    /// Redacts the values of sensitive parameters in a query string (with or without the leading '?' or '#').
    /// Never throws: a query that cannot be processed is redacted as a whole.
    /// </summary>
    public static string RedactQuery(string? query)
    {
        if (string.IsNullOrEmpty(query))
            return string.Empty;

        try
        {
            return RedactParameters(query);
        }
        catch (Exception)
        {
            return query[0] is '?' or '#' ? query[0] + RedactedValue : RedactedValue;
        }
    }

    /// <summary>Writes line breaks and other control characters except tabs as in a URL, so that they do nothing in a log or a terminal.</summary>
    internal static string EncodeControlCharacters(string text) =>
        ControlCharacters().Replace(text, character => Uri.EscapeDataString(character.Value));

    [GeneratedRegex(@"[\p{Cc}\u2028\u2029-[\t]]", RegexOptions.CultureInvariant)]
    private static partial Regex ControlCharacters();

    // Starts at the query, not at the URL: a search for the start of a URL takes quadratic time on a long path.
    [GeneratedRegex("""[?#][^\s"]*""", RegexOptions.CultureInvariant)]
    private static partial Regex Parameters();

    [GeneratedRegex("""(://[^\s/?#"@:]*:)[^\s/?#"]*@""", RegexOptions.CultureInvariant)]
    private static partial Regex Password();

    private static string RedactParameters(string query)
    {
        var result = new StringBuilder(query.Length);
        var start = 0;
        if (query[0] is '?' or '#')
        {
            result.Append(query[0]);
            start = 1;
        }

        while (start <= query.Length)
        {
            var separatorIndex = query.IndexOfAny(ParameterSeparators, start);
            var end = separatorIndex < 0 ? query.Length : separatorIndex;

            result.Append(RedactParameter(query[start..end]));
            if (separatorIndex >= 0)
                result.Append(query[separatorIndex]);

            start = end + 1;
        }

        return result.ToString();
    }

    private static string RedactParameter(string parameter)
    {
        var equalsIndex = parameter.IndexOf('=');
        if (equalsIndex < 0 || equalsIndex == parameter.Length - 1)
            return parameter;

        var name = parameter[..equalsIndex];
        var value = parameter[(equalsIndex + 1)..];

        return IsSensitive(Uri.UnescapeDataString(name)) || ContainsSensitiveNestedParameter(value)
            ? name + "=" + RedactedValue
            : parameter;
    }

    private static bool ContainsSensitiveNestedParameter(string value) =>
        DecodeRepeatedly(value)
            .Split(NestedUrlSeparators)
            .Any(IsSensitiveNestedParameter);

    private static bool IsSensitiveNestedParameter(string nestedParameter)
    {
        var equalsIndex = nestedParameter.IndexOf('=');
        return equalsIndex > 0
               && equalsIndex < nestedParameter.Length - 1
               && IsSensitive(nestedParameter[..equalsIndex]);
    }

    // Unwraps multiply-encoded values (returnUrl=%252Fcb%253Ftoken%253D...) up to a fixed bound.
    private static string DecodeRepeatedly(string value)
    {
        var decoded = value;
        for (var pass = 0; pass < MaxDecodePasses; pass++)
        {
            var next = Uri.UnescapeDataString(decoded);
            if (next == decoded)
                break;
            decoded = next;
        }

        return decoded;
    }
}
