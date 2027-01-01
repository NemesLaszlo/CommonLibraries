namespace CommonLibraries.Administration.Services.Export;

/// <summary>A column of an exported file.</summary>
/// <param name="Name">What stands in the first line.</param>
/// <param name="Width">About how many characters a spreadsheet shows. A CSV file has no widths.</param>
/// <param name="Value">The value of a row. Times are in UTC.</param>
internal sealed record ExportColumn<TRow>(string Name, int Width, Func<TRow, object?> Value);
