using CommonLibraries.Administration.Services.LogFiles;

namespace CommonLibraries.Tests.Administration.LogFiles;

public class LogLineReaderTests
{
    private LogTestFolder _folder = null!;

    [SetUp]
    public void Start() => _folder = new LogTestFolder();

    [TearDown]
    public void Stop() => _folder.Dispose();

    private static readonly string[] texts =
    [
        "",
        "\n",
        "one",
        "one\n",
        "one\r\n\ntwo\n",
        // Characters of one to four bytes on both sides of every border inside the reader.
        string.Concat(Enumerable.Range(0, 60_000).Select(i => (i % 5) switch { 0 => "a", 1 => "\u00e9", 2 => "\u20ac", 3 => "\U0001F600", _ => i % 95 == 4 ? "\n" : " " })),
        // No end, no space.
        string.Concat(Enumerable.Repeat("\U0001F600\u00e9", 100_000)),
        $"short\n{new string('x', 200_000)}\nshort\n",
        new string('x', LogLineReader.MaxLength),
        new string('x', LogLineReader.MaxLength) + "\n",
        new string('x', LogLineReader.MaxLength + 1)
    ];

    [Test]
    public async Task All_parts_together_are_the_file([Range(0, 10)] int index)
    {
        var lines = await linesOfAsync(texts[index]);
        Assert.That(string.Concat(lines.Select(l => l.IsEnd ? $"{l.Text}\n" : l.Text)) == texts[index], Is.True);
        Assert.That(lines.Select(l => l.Text.Length), Is.All.LessThanOrEqualTo(LogLineReader.MaxLength));
        Assert.That(lines.Count(l => l.IsStart), Is.EqualTo(texts[index].Split('\n').Length - (texts[index] is "" || texts[index].EndsWith('\n') ? 1 : 0)));
        Assert.That(lines.Skip(1).Select((l, i) => l.IsStart == lines[i].IsEnd), Is.All.True);
    }

    [Test]
    public async Task A_long_line_is_parted_behind_a_space()
    {
        var word = $"https://example.com/?token={new string('x', 1000)} ";
        var lines = await linesOfAsync(string.Concat(Enumerable.Repeat(word, 200)));
        Assert.That(lines, Has.Count.GreaterThan(3));
        Assert.That(lines.Select(l => l.Text.StartsWith("https://", StringComparison.Ordinal) && l.Text.EndsWith(' ')), Is.All.True);
    }

    [Test]
    public async Task A_file_that_grows_ends_where_it_ended_at_first()
    {
        var path = _folder.Add("a.log", "one\n");
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var reader = new LogLineReader(file);
        await File.AppendAllTextAsync(path, "two\n");
        Assert.That((await reader.ReadAsync(default))?.Text, Is.EqualTo("one"));
        Assert.That(await reader.ReadAsync(default), Is.Null);
    }

    private async Task<List<LogLine>> linesOfAsync(string text)
    {
        await using var file = File.OpenRead(_folder.Add("a.log", text));
        var reader = new LogLineReader(file);
        var lines = new List<LogLine>();
        while (await reader.ReadAsync(default) is { } line)
            lines.Add(line);
        return lines;
    }
}
