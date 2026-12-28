using System.Text;
using CommonLibraries.Administration.Services.Export;

namespace CommonLibraries.Tests.Administration.Export;

public class CsvWriterTests
{
    private static async Task<string> writeAsync(CsvSeparator separator, params object?[][] lines)
    {
        using var file = new MemoryStream();
        await using (var csv = new CsvWriter(file, separator))
            foreach (var line in lines)
                await csv.WriteLineAsync(line, CancellationToken.None);
        return Encoding.UTF8.GetString(file.ToArray());
    }

    [TestCase(CsvSeparator.Comma, ',')]
    [TestCase(CsvSeparator.Semicolon, ';')]
    [TestCase(CsvSeparator.Tab, '\t')]
    public async Task A_file_has_a_mark_quotes_and_its_separator(object separator, char expected) =>
        Assert.That(await writeAsync((CsvSeparator)separator, ["At", "P\u00e9cs"], [new DateTime(2026, 5, 1, 12, 0, 5, DateTimeKind.Utc), null]),
            Is.EqualTo($"\uFEFF\"At\"{expected}\"P\u00e9cs\"\r\n\"2026-05-01 12:00:05\"{expected}\"\"\r\n"));

    [TestCase("=1+1", "'=1+1")]
    [TestCase("+1", "'+1")]
    [TestCase("-1", "'-1")]
    [TestCase("@SUM(A1)", "'@SUM(A1)")]
    [TestCase("\t=1", "'\t=1")]
    [TestCase("\tx", "'\tx")]
    [TestCase("\r=1", "' =1")]
    [TestCase("\n=1", "' =1")]
    [TestCase("  =1", "'  =1")]
    [TestCase("\u00a0=1", "'\u00a0=1")]
    [TestCase("\uFF1D1", "'\uFF1D1")]
    [TestCase("a=1", "a=1")]
    [TestCase("ada@example.com", "ada@example.com")]
    [TestCase("say \"hi\"", "say \"\"hi\"\"")]
    [TestCase("\",=1", "\"\",=1")]
    [TestCase("one\r\ntwo\nthree", "one two three")]
    [TestCase("a,b;c", "a,b;c")]
    public async Task No_value_becomes_a_formula_or_another_cell(string value, string expected) =>
        Assert.That(await writeAsync(CsvSeparator.Comma, [value]), Is.EqualTo($"\uFEFF\"{expected}\"\r\n"));

    /// <summary>As the web server is: it refuses to write while a thread waits.</summary>
    private sealed class AsyncOnlyStream : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Synchronous operations are disallowed.");

        public override void Write(ReadOnlySpan<byte> buffer) => throw new InvalidOperationException("Synchronous operations are disallowed.");

        public override void Flush() => throw new InvalidOperationException("Synchronous operations are disallowed.");

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Written += buffer.Length;
            return ValueTask.CompletedTask;
        }

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public int Written { get; private set; }
    }

    [Test]
    public async Task It_streams_and_never_blocks()
    {
        using var file = new AsyncOnlyStream();
        await using (var csv = new CsvWriter(file, CsvSeparator.Comma))
        {
            for (var i = 0; i < 1000; i++)
                await csv.WriteLineAsync(["a value of a line", i], CancellationToken.None);
            Assert.That(file.Written, Is.GreaterThan(20_000), "most of it is out before the end");
        }
    }
}
