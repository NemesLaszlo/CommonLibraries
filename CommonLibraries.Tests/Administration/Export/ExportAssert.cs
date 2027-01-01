using System.Globalization;
using System.Net;
using System.Text;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;

namespace CommonLibraries.Tests.Administration.Export;

internal static class ExportAssert
{
    /// <summary>Exports in both formats and checks that the files have the same rows, and as many as expected.</summary>
    public static async Task AssertExportsAsync(this WebApplication app, string path, string query, string cookie, int expectedRows)
    {
        var csv = Encoding.UTF8.GetString(await downloadAsync($"{path}/csv?{query}"));
        var lines = csv.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.That(lines, Has.Length.EqualTo(expectedRows + 1), $"CSV, {query}");

        var excel = ExcelFile.Read(await downloadAsync($"{path}/xlsx?{query}"));
        Assert.That(excel.Rows.Select((_, row) => string.Join(',', excel.ValuesOf(row).Select(asInCsv))), Is.EqualTo(lines), $"Excel, {query}");

        async Task<byte[]> downloadAsync(string address)
        {
            using var response = await app.SendAsync(HttpMethod.Get, address, cookie);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), address);
            return await response.Content.ReadAsByteArrayAsync();
        }
    }

    private static string asInCsv(object? value)
    {
        var text = value is DateTime time ? time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture);
        return $"\"{text?.Replace("\"", "\"\"")}\"";
    }
}
