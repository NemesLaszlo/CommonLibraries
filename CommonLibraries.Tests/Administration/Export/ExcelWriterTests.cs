using CommonLibraries.Administration.Services.Export;

namespace CommonLibraries.Tests.Administration.Export;

public class ExcelWriterTests
{
    private const string Cut = "... [cut at 32767 characters, the limit of an Excel cell]";

    private static async Task<ExcelFile> writeAsync(params object?[][] rows)
    {
        using var file = new MemoryStream();
        await using (var excel = new ExcelWriter(file))
        {
            await excel.WriteHeaderAsync<object>("Books", [new("At (UTC)", 20, r => r), new("P\u00e9cs", 32, r => r)]);
            foreach (var row in rows)
                await excel.WriteRowAsync(row);
        }
        return ExcelFile.Read(file.ToArray());
    }

    [Test]
    public async Task A_file_has_a_sheet_with_a_header()
    {
        var file = await writeAsync();
        Assert.That(file.SheetName, Is.EqualTo("Books"));
        Assert.That(file.Rows, Has.Length.EqualTo(1));
        Assert.That(file.ValuesOf(0), Is.EqualTo(new[] { "At (UTC)", "P\u00e9cs" }));
        Assert.That(file.FrozenRows, Is.EqualTo(1));
        Assert.That(file.Widths, Is.EqualTo([20, 32]));
    }

    [Test]
    public async Task Times_are_dates_in_utc_and_numbers_are_numbers()
    {
        var noon = new DateTime(2026, 5, 1, 12, 0, 5, 987, DateTimeKind.Utc);
        var id = Guid.NewGuid();
        var file = await writeAsync([noon, noon.ToLocalTime(), 404, id, null, ""]);
        var whole = new DateTime(2026, 5, 1, 12, 0, 5, DateTimeKind.Utc);
        Assert.That(file.ValuesOf(1), Is.EqualTo(new object?[] { whole, whole, 404, $"{id}", null, "" }));
        Assert.That(file.Rows[1][0].Format, Is.EqualTo("yyyy-mm-dd hh:mm:ss"));
    }

    [TestCase("=1+1")]
    [TestCase("+1")]
    [TestCase("-1")]
    [TestCase("@SUM(A1)")]
    [TestCase("\t=1")]
    [TestCase("  =1")]
    [TestCase("\uFF1D1")]
    [TestCase("=HYPERLINK(\"https://example.com\",\"open\")")]
    [TestCase("0012")]
    [TestCase("<f>1+1</f>")]
    [TestCase("a & b < c > \"d\" 'e'")]
    [TestCase("_x0041_", Description = "what Excel itself would read as A")]
    [TestCase("one\ntwo")]
    [TestCase("\u00c1gnes \U0001F600")]
    public async Task Every_text_stays_a_text(string value)
    {
        var file = await writeAsync([value]);
        // Excel reads _x005F_ as an underscore.
        Assert.That(((string)file.ValuesOf(1)[0]!).Replace("_x005F_", "_"), Is.EqualTo(value));
        Assert.That(file.Rows[1][0].Format, Is.EqualTo("@"), "so that it does not become a formula when somebody edits the cell");
        Assert.That(file.HasFormulas, Is.False);
    }

    [Test]
    public async Task Characters_that_no_file_can_have_are_left_out() =>
        Assert.That((await writeAsync(["a\0b\u001b[31mc\uFFFFd\uD83De"])).ValuesOf(1), Is.EqualTo(new[] { "ab[31mcde" }));

    [Test]
    public async Task A_text_that_is_too_long_for_a_cell_is_cut_and_says_so()
    {
        var fits = new string('a', 32767);
        // The cut is in the middle of an emoji.
        var pair = new string('b', 32767 - Cut.Length - 1) + "\U0001F600" + new string('b', 100);
        var file = await writeAsync([fits, fits + "a", pair]);
        Assert.That(file.ValuesOf(1), Is.EqualTo(new[] { fits, fits[..^Cut.Length] + Cut, new string('b', 32767 - Cut.Length - 1) + Cut }));
    }

    [Test]
    public async Task It_streams_and_never_blocks()
    {
        using var file = new AsyncOnlyStream();
        var body = new AsyncOutput(file, CancellationToken.None);
        // Text that no ZIP makes small.
        var random = new Random(1);
        var bytes = new byte[300];
        await using (var excel = new ExcelWriter(body))
        {
            await excel.WriteHeaderAsync<object>("Books", [new("Text", 20, r => r)]);
            for (var i = 0; i < 5000; i++)
            {
                random.NextBytes(bytes);
                await excel.WriteRowAsync([Convert.ToBase64String(bytes), i]);
            }
            Assert.That(file.Written, Is.GreaterThan(1_300_000), "most of it is out before the end");
        }
        await body.FlushAsync();
        var read = ExcelFile.Read(file.ToArray());
        Assert.That(read.Rows, Has.Length.EqualTo(5001));
        Assert.That(read.ValuesOf(5000)[1], Is.EqualTo(4999));
    }

    [Test]
    public async Task Nothing_is_sent_after_the_caller_has_left()
    {
        using var left = new CancellationTokenSource();
        using var file = new AsyncOnlyStream();
        var body = new AsyncOutput(file, left.Token);
        await body.WriteAsync(new byte[100_000]);
        await left.CancelAsync();
        Assert.That(async () => await body.WriteAsync(new byte[100_000]), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(file.Written, Is.EqualTo(100_000));
    }
}
