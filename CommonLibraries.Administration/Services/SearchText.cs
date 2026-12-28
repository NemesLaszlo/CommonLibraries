namespace CommonLibraries.Administration.Services;

/// <summary>
/// The text of a search in two forms, to compare both with a column in lower case. Some databases know only the letters from A to Z when
/// they make a text lower case, so the other letters are also compared as they were typed.
/// </summary>
/// <param name="Lower">All letters in lower case.</param>
/// <param name="AsTyped">Only A to Z in lower case.</param>
internal sealed record SearchText(string Lower, string AsTyped)
{
    /// <summary>Null when there is nothing to search for.</summary>
    public static SearchText? Of(string? text) => text?.Trim() is { Length: > 0 } search
        ? new SearchText(search.ToLowerInvariant(), string.Concat(search.Select(c => char.IsAsciiLetterUpper(c) ? char.ToLowerInvariant(c) : c)))
        : null;
}
