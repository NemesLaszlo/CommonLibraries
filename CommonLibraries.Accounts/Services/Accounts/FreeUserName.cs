using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>User names for people who did not choose one here.</summary>
internal static partial class FreeUserName
{
    private const int Longest = 40;
    private const int Numbered = 20;

    /// <summary>
    /// The name with the characters that a registration allows: a directory and a provider can have others, such as spaces. A name
    /// shorter than those of a registration is fine, because companies have them.
    /// </summary>
    public static string Of(string? name)
    {
        var allowed = notAllowed().Replace(name ?? "", "-").Normalize().Trim('-');
        return allowed.Length == 0 ? "user" : cut(allowed, Longest);
    }

    /// <summary>
    /// The name, and then others like it: <c>ada</c>, <c>ada-2</c> and so on. The last one has a random number, so there is a free one
    /// also when very many people have the same name.
    /// </summary>
    public static IReadOnlyList<string> LikeThis(string name) =>
    [
        name,
        .. Enumerable.Range(2, Numbered - 1).Select(number => withNumber(name, number)),
        withNumber(name, RandomNumberGenerator.GetInt32(100_000_000, int.MaxValue))
    ];

    private static string withNumber(string name, int number)
    {
        var end = string.Create(CultureInfo.InvariantCulture, $"-{number}");
        return cut(name, Longest - end.Length) + end;
    }

    private static string cut(string name, int length) => name.Length > length ? name[..length] : name;

    [GeneratedRegex(@"[^\p{L}\p{M}\p{N}._-]+")]
    private static partial Regex notAllowed();
}
