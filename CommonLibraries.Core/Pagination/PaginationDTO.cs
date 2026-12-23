namespace CommonLibraries;

/// <summary>One page of a list.</summary>
public class PaginationDTO<T>
{
    /// <summary>How many items were skipped.</summary>
    public required int Offset { get; init; }

    /// <summary>The page size that was asked for; null when there was none.</summary>
    public int? Count { get; init; }

    /// <summary>How many items there are on all pages.</summary>
    public required int TotalItemCount { get; init; }

    /// <summary>The items of this page.</summary>
    public required IEnumerable<T> Items { get; init; }
}
