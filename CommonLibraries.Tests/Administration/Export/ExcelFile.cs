using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace CommonLibraries.Tests.Administration.Export;

/// <summary>Reads an exported Excel file from its XML, without the library that wrote it.</summary>
internal sealed class ExcelFile
{
    private static readonly XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private ExcelFile(XDocument workbook, XDocument styles, XDocument sheet)
    {
        SheetName = (string)workbook.Descendants(ns + "sheet").Single().Attribute("name")!;
        HasFormulas = sheet.Descendants(ns + "f").Any();
        FrozenRows = (int?)sheet.Descendants(ns + "pane").SingleOrDefault()?.Attribute("ySplit") ?? 0;
        Widths = [.. sheet.Descendants(ns + "col").Select(c => (int)c.Attribute("width")!)];
        var formats = styles.Descendants(ns + "numFmt").ToDictionary(f => (int)f.Attribute("numFmtId")!, f => (string)f.Attribute("formatCode")!);
        int[] formatOfStyle = [.. styles.Descendants(ns + "cellXfs").Elements().Select(x => (int)x.Attribute("numFmtId")!)];
        Rows = [.. sheet.Descendants(ns + "row").Select(row => row.Elements(ns + "c").Select(cell => read(cell, formats, formatOfStyle)).ToArray())];
    }

    public string SheetName { get; }

    public bool HasFormulas { get; }

    public int FrozenRows { get; }

    public int[] Widths { get; }

    /// <summary>Each row with its cells, the header first.</summary>
    public (object? Value, string? Format)[][] Rows { get; }

    /// <summary>The values of a row: text, a number, a time in UTC, or null.</summary>
    public object?[] ValuesOf(int row) => [.. Rows[row].Select(c => c.Value)];

    /// <exception cref="InvalidDataException">The file is damaged, or not all of it is there.</exception>
    public static ExcelFile Read(byte[] file)
    {
        using var archive = new ZipArchive(new MemoryStream(file));
        return new ExcelFile(open("xl/workbook.xml"), open("xl/styles.xml"), open("xl/worksheets/sheet1.xml"));

        XDocument open(string name)
        {
            using var stream = archive.GetEntry(name)!.Open();
            return XDocument.Load(stream, LoadOptions.PreserveWhitespace);
        }
    }

    private static (object? Value, string? Format) read(XElement cell, Dictionary<int, string> formats, int[] formatOfStyle)
    {
        // 49 is the format "Text", which every spreadsheet knows by its number.
        var id = formatOfStyle[(int?)cell.Attribute("s") ?? 0];
        var format = id == 49 ? "@" : formats.GetValueOrDefault(id);
        if ((string?)cell.Attribute("t") == "inlineStr")
            return ((string)cell.Element(ns + "is")!, format);
        if (cell.Element(ns + "v") is not { } value)
            return (null, format);
        var number = double.Parse(value.Value, CultureInfo.InvariantCulture);
        return (format?.Contains("yyyy") == true ? DateTime.SpecifyKind(DateTime.FromOADate(number), DateTimeKind.Utc) : number, format);
    }
}
