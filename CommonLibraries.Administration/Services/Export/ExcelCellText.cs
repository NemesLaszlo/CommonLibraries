namespace CommonLibraries.Administration.Services.Export;

/// <summary>The text of an Excel cell, which holds at most <see cref="MaxLength"/> characters. Excel calls a file with a longer one damaged.</summary>
internal static class ExcelCellText
{
    public const int MaxLength = 32767;

    private static readonly string mark = $"... [cut at {MaxLength} characters, the limit of an Excel cell]";

    /// <summary>Cuts a text that does not fit and says so at its end.</summary>
    public static string Cut(string text)
    {
        if (text.Length <= MaxLength)
            return text;
        var length = MaxLength - mark.Length;
        // Some characters, such as emojis, are a pair. Half of one is not valid.
        if (char.IsHighSurrogate(text[length - 1]))
            length--;
        return text[..length] + mark;
    }
}
