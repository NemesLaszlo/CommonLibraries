namespace CommonLibraries.Administration.Services;

internal static class TextExtensions
{
    /// <summary>The beginning of a text that is longer than its column. A character of two parts, such as an emoji, stays whole.</summary>
    public static string Cut(this string text, int length) =>
        text.Length <= length ? text : text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
}
