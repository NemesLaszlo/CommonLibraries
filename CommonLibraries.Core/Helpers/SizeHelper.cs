using System.Globalization;
using System.Text.RegularExpressions;

namespace CommonLibraries.Core.Helpers;

/// <summary>Reads sizes as people write them.</summary>
public static partial class SizeHelper
{
    /// <summary>The number of bytes in a text such as <c>512b</c>, <c>15kb</c>, <c>20 MB</c> or <c>1gb</c>; 1 kb is 1024 bytes.</summary>
    /// <exception cref="FormatException">The text has another format, or the size is too large.</exception>
    public static long GetSize(string humanSize)
    {
        var match = sizePattern().Match(humanSize);
        if (!match.Success)
            throw new FormatException($"'{humanSize}' is not a size. Examples: 512b, 15kb, 20mb, 1gb.");
        var power = match.Groups["unit"].Value.ToLowerInvariant() switch { "b" => 0, "kb" => 1, "mb" => 2, _ => 3 };
        try
        {
            return checked(long.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture) * (1L << (10 * power)));
        }
        catch (OverflowException ex)
        {
            throw new FormatException($"'{humanSize}' is too large.", ex);
        }
    }

    [GeneratedRegex(@"^\s*(?<number>[0-9]+)\s*(?<unit>b|kb|mb|gb)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex sizePattern();
}
