using System.Text;
using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Models.LogFiles.DTOs;
using CommonLibraries.Administration.Services.LogFiles;

namespace CommonLibraries.Tests.Administration.LogFiles;

public class LogFilePartTests
{
    private LogTestFolder _folder = null!;

    [SetUp]
    public void Start() => _folder = new LogTestFolder();

    [TearDown]
    public void Stop() => _folder.Dispose();

    [Test]
    public async Task A_small_file_is_one_part()
    {
        var part = await partOfAsync(bytesOf("one\ntwo\n"));
        Assert.That((part.Name, part.Size, part.Start, part.End, part.Text, part.Cut), Is.EqualTo(("a.log", 8L, 0L, 8L, "one\ntwo\n", false)));
    }

    [Test]
    public async Task An_empty_file_is_an_empty_part()
    {
        var part = await partOfAsync([]);
        Assert.That((part.Size, part.Start, part.End, part.Text, part.Cut), Is.EqualTo((0L, 0L, 0L, "", false)));
    }

    [Test]
    public async Task The_parts_of_a_large_file_start_at_a_line_and_are_all_of_it()
    {
        var text = string.Concat(Enumerable.Range(0, 100_000).Select(i => $"line {i} caf\u00e9\n"));
        var parts = await allPartsOfAsync(bytesOf(text));
        Assert.That(parts, Has.Count.GreaterThan(2));
        Assert.That(string.Concat(parts.Select(p => p.Text)) == text, Is.True);
        Assert.That(parts.Select(p => p.Cut), Is.All.False);
        Assert.That(parts.Select(p => p.Text.StartsWith("line ", StringComparison.Ordinal) && p.Text.EndsWith('\n')), Is.All.True);
        Assert.That(parts.Select(p => p.End - p.Start), Is.All.LessThanOrEqualTo(LogFilePart.MaxLength));
    }

    [Test]
    public async Task A_line_that_starts_exactly_where_the_part_does_is_whole()
    {
        var part = await partOfAsync(bytesOf($"one\n{new string('x', LogFilePart.MaxLength - 1)}\n"));
        Assert.That((part.Start, part.Text.Length, part.Cut), Is.EqualTo((4L, LogFilePart.MaxLength, false)));
    }

    [TestCase("\u20ac")]
    [TestCase("\U0001F600")]
    [TestCase("word ")]
    public async Task A_line_longer_than_a_part_is_cut_between_two_characters(string repeated)
    {
        var text = string.Concat(Enumerable.Repeat(repeated, 1_200_000 / Encoding.UTF8.GetByteCount(repeated)));
        var parts = await allPartsOfAsync(bytesOf(text));
        Assert.That(string.Concat(parts.Select(p => p.Text)) == text, Is.True);
        Assert.That(parts.Select(p => p.Cut), Is.EqualTo(parts.Select((_, i) => i > 0)));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public async Task Half_a_character_at_the_end_is_left_out(int written)
    {
        var part = await partOfAsync([.. bytesOf("one "), .. bytesOf("\U0001F600")[..written]]);
        Assert.That((part.Text, part.End, part.Size), Is.EqualTo(("one ", 4L, 4L + written)));
    }

    [Test]
    public async Task Bytes_that_are_no_text_are_shown_as_such()
    {
        var part = await partOfAsync([0xFF, 0x80, 0x80, 0x80, 0x80, 0x80, (byte)'a']);
        Assert.That(part.Text, Does.EndWith("a").And.Contain("\uFFFD"));
    }

    [Test]
    public async Task What_an_earlier_version_did_not_hide_is_hidden_now()
    {
        var line = "2026-05-01 12:00:00.000 INF [1] GET https://example.com/cb?token=abc123 ";
        var parts = await allPartsOfAsync(bytesOf(string.Concat(Enumerable.Repeat(line, 20_000))));
        Assert.That(parts, Has.Count.GreaterThan(2));
        Assert.That(string.Concat(parts.Select(p => p.Text)), Does.Not.Contain("abc123").And.Contain("token=***"));
    }

    [Test]
    public async Task A_place_behind_the_end_is_the_end() =>
        Assert.That((await partOfAsync(bytesOf("one\n"), before: 1000)).Text, Is.EqualTo("one\n"));

    private static byte[] bytesOf(string text) => Encoding.UTF8.GetBytes(text);

    private async Task<LogFilePartDTO> partOfAsync(byte[] content, long? before = null)
    {
        var path = Path.Combine(_folder.Path, "a.log");
        await File.WriteAllBytesAsync(path, content);
        await using var stream = File.OpenRead(path);
        return await LogFilePart.ReadAsync(new LogFile("a.log", "web-1", content.Length, DateTime.UtcNow, path), stream, before, default);
    }

    /// <summary>The parts as a reader asks for them, from the end to the start; in the order of the file.</summary>
    private async Task<List<LogFilePartDTO>> allPartsOfAsync(byte[] content)
    {
        var parts = new List<LogFilePartDTO> { await partOfAsync(content) };
        while (parts[0].Start > 0)
        {
            var before = await partOfAsync(content, parts[0].Start);
            Assert.That(before.End, Is.EqualTo(parts[0].Start));
            parts.Insert(0, before);
        }
        return parts;
    }
}
