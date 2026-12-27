using System.Security.Cryptography;
using System.Text;

namespace CommonLibraries;

/// <summary>
/// The form in which names and emails are compared: a hash, because every database compares hex digits alike and each has rules
/// of its own for letters. Store it in a column next to the readable text, with an index.
/// </summary>
public static class ComparisonForm
{
    /// <summary>The length of every result, for the column.</summary>
    public const int Length = 64;

    /// <summary>
    /// Spaces around the text and upper case do not count, accents do: <c>José</c> is <c>josé</c>, and <c>jose</c> is another name.
    /// The result can be stored, because the rule never changes. It needs ICU: in the globalization-invariant mode of .NET, an
    /// accent that is a character of its own gives another result.
    /// </summary>
    /// <exception cref="ArgumentException">The text is not valid Unicode: it has half of a surrogate pair.</exception>
    public static string Of(string text)
    {
        // Twice, because some capital letters with an accent are two characters and the small letter is one, such as J with a caron.
        var lower = text.Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant().Normalize(NormalizationForm.FormC);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(lower)));
    }
}
