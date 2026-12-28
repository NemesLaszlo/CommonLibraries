using System.Text.RegularExpressions;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>The DNS name of a domain of Active Directory.</summary>
internal static partial class DomainName
{
    /// <summary>
    /// The domain in which an entry is: <c>corp.example.com</c> for <c>CN=Ada,OU=Staff,DC=corp,DC=example,DC=com</c>. Empty when the name
    /// has none.
    /// </summary>
    public static string Of(string distinguishedName) =>
        string.Join('.', domainParts().Match(distinguishedName).Groups["label"].Captures.Select(c => c.Value));

    /// <summary>True when both are the same domain.</summary>
    public static bool IsSame(string one, string other) => one.Equals(other, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the domain is the other one, or below it.</summary>
    public static bool IsIn(string domain, string other) => IsSame(domain, other) || domain.EndsWith($".{other}", StringComparison.OrdinalIgnoreCase);

    /// <summary>The top entry of the domain, such as <c>DC=corp,DC=example,DC=com</c>.</summary>
    public static string RootOf(string domain) => string.Join(',', domain.Split('.').Select(label => $"DC={label}"));

    // A comma behind a \ is a part of a name. Whoever may name an entry could write another domain there.
    [GeneratedRegex(@"(?:^|(?<=(?:^|[^\\])(?:\\\\)*),)\s*DC\s*=\s*(?<label>[^\\,=\s]+)\s*(?:,\s*DC\s*=\s*(?<label>[^\\,=\s]+)\s*)*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex domainParts();
}
