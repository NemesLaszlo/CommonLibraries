using CommonLibraries.AspNetCore.Filters;

namespace CommonLibraries.Administration.Services;

internal static class TextExtensions
{
    /// <summary>The beginning of a text that is longer than its column. A character of two parts, such as an emoji, stays whole.</summary>
    public static string Cut(this string text, int length) =>
        text.Length <= length ? text : text[..(length > 0 && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];

    /// <summary>A text for a column of this length. A line break or another control character is written as in an address.</summary>
    public static string ToColumn(this string text, int length) => RequestUrlRedactor.EncodeControlCharacters(text).Cut(length);

    /// <summary>The texts of a filter. A query string such as "kinds=" has an empty one.</summary>
    public static string[] WithoutEmpty(this string[] texts) => [.. texts.Where(t => !string.IsNullOrEmpty(t))];
}
