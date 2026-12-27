using System.Security.Cryptography;
using System.Text;

namespace CommonLibraries.Accounts.Database;

/// <summary>The SHA-256 of a text as hex digits, for what is compared exactly. Names and emails have <see cref="ComparisonForm"/>.</summary>
internal static class Sha256Hex
{
    /// <summary>The length of every result, for the columns.</summary>
    public const int Length = 64;

    public static string Of(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
