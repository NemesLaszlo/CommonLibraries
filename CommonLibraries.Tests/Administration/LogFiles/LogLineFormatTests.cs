using CommonLibraries.Administration.Services.LogFiles;
using Serilog;
using Serilog.Events;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>The form of an entry. The search reads it, and so do people and other programs.</summary>
public class LogLineFormatTests
{
    private static string written(Action<ILogger> write)
    {
        var sink = new TextSink();
        using var log = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger();
        write(log);
        return sink.Text;
    }

    [Test]
    [SetCulture("hu-HU")]
    public void An_entry_starts_with_time_level_and_request()
    {
        var text = written(log => log.ForContext("RequestId", "0HN1:00000003").Warning("Price is {Price} for {Name}", 1.5, "ada"));
        Assert.That(text, Does.EndWith(" WRN [0HN1:00000003] Price is 1.5 for ada\n"));
        Assert.That(LogLineFormat.TryRead(text.TrimEnd('\n'), out var head), Is.True);
        Assert.That((head.Level, head.RequestId, head.Text), Is.EqualTo(("WRN", "0HN1:00000003", "Price is 1.5 for ada")));
        Assert.That(head.At, Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(1)));
        Assert.That(head.At.Kind, Is.EqualTo(DateTimeKind.Utc));
    }

    [Test]
    public void Without_a_request_the_place_of_its_id_is_empty()
    {
        var text = written(log => log.Information("Started"));
        Assert.That(text, Does.EndWith(" INF [] Started\n"));
        Assert.That(LogLineFormat.TryRead(text.TrimEnd('\n'), out var head), Is.True);
        Assert.That((head.RequestId, head.Text), Is.EqualTo(("", "Started")));
    }

    [Test]
    public void Every_level_has_three_letters()
    {
        var text = written(log =>
        {
            foreach (var level in Enum.GetValues<LogEventLevel>())
                log.Write(level, "x");
        });
        Assert.That(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l[24..27]),
            Is.EqualTo(["VRB", "DBG", "INF", "WRN", "ERR", "FTL"]));
    }

    [TestCase("\n")]
    [TestCase("\r")]
    [TestCase("\r\n")]
    [TestCase("\u2028")]
    [TestCase("\u0085")]
    [TestCase("\f")]
    public void A_value_with_a_line_break_cannot_pretend_to_be_an_entry(string lineBreak)
    {
        var text = written(log => log.Information("Name: {Name:l}", $"ada{lineBreak}2026-05-01 12:00:00.000 ERR [1] The shop is broken"));
        var lines = text.TrimEnd('\n').Split('\n', '\r', '\u2028', '\u0085', '\f');
        Assert.That(lines, Has.Length.EqualTo(2));
        Assert.That(lines[1], Is.EqualTo("  2026-05-01 12:00:00.000 ERR [1] The shop is broken"));
        Assert.That(LogLineFormat.TryRead(lines[1], out _), Is.False);
    }

    [Test]
    public void An_exception_follows_in_indented_lines()
    {
        var text = written(log => log.Error(new InvalidOperationException("one\ntwo", new IOException("three")), "Failed"));
        var lines = text.TrimEnd('\n').Split('\n');
        Assert.That(lines[0], Does.EndWith("ERR [] Failed"));
        Assert.That(lines[1..], Is.All.StartsWith("  "));
        Assert.That(lines[1..3], Is.EqualTo(["  System.InvalidOperationException: one", "  two"]));
    }

    [Test]
    public void An_id_cannot_end_its_place()
    {
        var text = written(log => log.ForContext("RequestId", "a] b\n" + new string('x', 100)).Information("Hello"));
        Assert.That(LogLineFormat.TryRead(text.TrimEnd('\n'), out var head), Is.True);
        Assert.That((head.RequestId, head.Text), Is.EqualTo(($"a) b%0A{new string('x', 57)}", "Hello")));
        Assert.That(LogLineFormat.IdOf(head.RequestId), Is.EqualTo(head.RequestId), "is the same when somebody searches for it");
    }

    [Test]
    public void Control_characters_do_nothing_in_a_terminal() =>
        Assert.That(written(log => log.Information("Name: {Name:l}", "a\u001B[2Jb\0c\td")), Does.EndWith("Name: a%1B[2Jb%00c\td\n"));

    // The redaction of the logger sees the values only.
    [Test]
    public void Credentials_in_an_address_are_hidden_also_outside_of_the_values()
    {
        var address = "https://ada:hunter2@example.com/cb?token=abc123&page=2";
#pragma warning disable CA2254 // An application that puts its messages together by hand is what this is about.
        var text = written(log => log.Error(new InvalidOperationException($"No answer from {address}"), $"Calling {address}"));
#pragma warning restore CA2254
        Assert.That(text, Does.Not.Contain("hunter2").And.Not.Contain("abc123"));
        Assert.That(text.Split('\n')[..2], Is.All.Contain("https://ada:***@example.com/cb?token=***&page=2"));
    }

    [TestCase("")]
    [TestCase("  at Shop.Pay()")]
    [TestCase("2026-05-01 12:00:00.000")]
    [TestCase("2026-05-01 12:00:00.000 INF [0HN1")]
    [TestCase("2026-13-01 12:00:00.000 INF [0HN1] text")]
    [TestCase("[12:00:00 INF 0HN1] The line of another program")]
    [TestCase("2026-05-01 12:00:00.000 +02:00 [INF] The form that Serilog has without a setting")]
    public void Other_lines_do_not_start_an_entry(string line) => Assert.That(LogLineFormat.TryRead(line, out _), Is.False);

    [Test]
    public void The_time_of_another_format_is_not_taken_for_UTC() =>
        Assert.That(LogLineFormat.TryReadTime("2026-05-01 12:00:00.000 +02:00 [INF] Paid", out _), Is.False);
}
