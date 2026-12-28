namespace CommonLibraries.Administration.Services.Export;

/// <summary>What stands between two values of a CSV file. Which one a spreadsheet expects depends on the language of the computer.</summary>
internal enum CsvSeparator
{
    Comma,
    Semicolon,
    Tab
}
