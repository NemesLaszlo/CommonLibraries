using System.Globalization;
using System.Text;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Writes search filters. Every value goes through here, so nobody can change a filter with what they type.</summary>
internal static class LdapFilter
{
    public static string IsEqual(string attribute, string value) => $"({attribute}={Escape(value)})";

    public static string IsEqual(string attribute, byte[] value) => $"({attribute}={string.Concat(value.Select(b => $"\\{b:x2}"))})";

    public static string All(params string[] filters) => $"(&{string.Concat(filters)})";

    public static string Any(params IEnumerable<string> filters) => $"(|{string.Concat(filters)})";

    /// <summary>The value as it has to be in a filter to match literally (RFC 4515).</summary>
    public static string Escape(string value)
    {
        var escaped = new StringBuilder(value.Length);
        foreach (var c in value)
            if (c is '*' or '(' or ')' or '\\' or '/' || char.IsAscii(c) && char.IsControl(c))
                escaped.Append('\\').Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
            else
                escaped.Append(c);
        return escaped.ToString();
    }
}
