using System.Globalization;
using LargeXlsx;

namespace CommonLibraries.Administration.Services.Export;

/// <summary>
/// Writes an Excel file with one sheet, row by row. The values come from everybody who uses the application, so all of them are written as
/// text and never as a formula. <see cref="DisposeAsync"/> writes the end of the file.
/// </summary>
internal sealed class ExcelWriter(Stream stream) : IAsyncDisposable
{
    /// <summary>
    /// The most rows to export. A sheet has 1,048,576. The difference leaves room for those that are added after the rows were counted, such
    /// as the entry of the export itself.
    /// </summary>
    public const int MaxRows = 1_000_000;

    // In a cell with the format "Text", "=1+1" stays a text even after somebody has edited the cell.
    private static readonly XlsxStyle textStyle = XlsxStyle.Default.With(XlsxNumberFormat.Text);
    private static readonly XlsxStyle headerStyle = textStyle.With(XlsxFont.Default.WithBold());
    private static readonly XlsxStyle timeStyle = XlsxStyle.Default.With(new XlsxNumberFormat("yyyy-mm-dd hh:mm:ss"));

    // Control characters have no place in the XML of the file, so they are left out.
    private readonly XlsxWriter _file = new(stream, skipInvalidCharacters: true);

    /// <summary>Begins the sheet. The names of the columns stay in view when somebody scrolls.</summary>
    public async Task WriteHeaderAsync<TRow>(string sheet, IReadOnlyList<ExportColumn<TRow>> columns)
    {
        await _file.BeginWorksheetAsync(sheet, splitRow: 1, columns: columns.Select(c => XlsxColumn.Formatted(c.Width)));
        await _file.BeginRowAsync();
        foreach (var column in columns)
            _file.Write(column.Name, headerStyle);
    }

    /// <summary>Writes a row. A time becomes a date of Excel, in UTC and in whole seconds, and a whole number a number.</summary>
    public async Task WriteRowAsync(IEnumerable<object?> values)
    {
        await _file.BeginRowAsync();
        foreach (var value in values)
            write(value);
    }

    public ValueTask DisposeAsync() => _file.DisposeAsync();

    private void write(object? value) => _ = value switch
    {
        null => _file.Write(),
        int number => _file.Write(number),
        DateTime time => _file.Write(time.ToUtcSeconds(), timeStyle),
        _ => _file.Write(ExcelCellText.Cut(Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""), textStyle)
    };
}
