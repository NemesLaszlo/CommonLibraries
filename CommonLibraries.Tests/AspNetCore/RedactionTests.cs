using CommonLibraries.AspNetCore.Filters;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace CommonLibraries.Tests.AspNetCore;

public class RedactionTests
{
    private sealed class EventSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    [TestCase("?a=1&b=2", "?a=1&b=2")]
    [TestCase("?ACCESS_TOKEN=x&a=1", "?ACCESS_TOKEN=***&a=1")]
    [TestCase("a=1;client_secret=x", "a=1;client_secret=***")]
    [TestCase("?code=x&state=y", "?code=***&state=***")]
    [TestCase("?token=", "?token=")]
    [TestCase("?tok%65n=x", "?tok%65n=***")]
    [TestCase("?returnUrl=%2Fcb%3Ftoken%3Dx", "?returnUrl=***")]
    [TestCase("?returnUrl=%252Fcb%253Ftoken%253Dx", "?returnUrl=***")]
    [TestCase("?returnUrl=%2Fbooks%3Fpage%3D2", "?returnUrl=%2Fbooks%3Fpage%3D2")]
    [TestCase("?X-Amz-Signature=x&X-Amz-Date=1", "?X-Amz-Signature=***&X-Amz-Date=1")]
    [TestCase("?reset_code=x&otp=1&resetCode=2&barcode=3", "?reset_code=***&otp=***&resetCode=***&barcode=3")]
    [TestCase("?passenger=a&pass=b&inside=c&cookie=d", "?passenger=a&pass=***&inside=c&cookie=***")]
    [TestCase("#id_token=x&a=1", "#id_token=***&a=1")]
    [TestCase("?passcode=x&PHPSESSID=y&pin=z&shipping=a", "?passcode=***&PHPSESSID=***&pin=***&shipping=a")]
    [TestCase("", "")]
    [TestCase(null, "")]
    public void Credentials_in_a_query_are_replaced(string? query, string expected) =>
        Assert.That(RequestUrlRedactor.RedactQuery(query), Is.EqualTo(expected));

    [Test]
    public void The_path_of_a_url_stays() => Assert.Multiple(() =>
    {
        Assert.That(RequestUrlRedactor.RedactPathAndQuery("/token/a?key=x"), Is.EqualTo("/token/a?key=***"));
        Assert.That(RequestUrlRedactor.RedactPathAndQuery("/token/a"), Is.EqualTo("/token/a"));
    });

    [Test]
    public void Credentials_in_headers_are_replaced()
    {
        var headers = new HeaderDictionary
        {
            ["Accept"] = "text/html",
            ["Set-Cookie"] = "a",
            ["X-Session-Id"] = "b",
            ["X-XSRF-TOKEN"] = "c",
            ["Referer"] = "https://a.example/reset?token=hidden&a=1",
            ["X-Signature"] = "d",
            ["Cf-Access-Jwt-Assertion"] = "e"
        };
        Assert.That(RequestHeaderRedactor.Format(headers).Split('\n'),
            Is.EquivalentTo(["Accept=text/html", "Set-Cookie=***", "X-Session-Id=***", "X-XSRF-TOKEN=***",
                "Referer=https://a.example/reset?token=***&a=1", "X-Signature=***", "Cf-Access-Jwt-Assertion=***"]));
    }

    [TestCase("cb?code=hidden", "cb?code=***")]
    [TestCase("#access_token=hidden", "#access_token=***")]
    [TestCase("/x?token=<hidden>&a=1", "/x?token=***&a=1")]
    [TestCase("/x?token=hid'den", "/x?token=***")]
    [TestCase("/#/route?token=hidden", "/#/route?token=***")]
    [TestCase("https://user:hidden@a.example/b", "https://user:***@a.example/b")]
    [TestCase("mail to a@b.example", "mail to a@b.example")]
    [TestCase("href=\"/a?token=hidden\" b", "href=\"/a?token=***\" b")]
    public void Urls_are_found_in_any_text(string text, string expected) =>
        Assert.That(RequestUrlRedactor.RedactUrlsIn(text), Is.EqualTo(expected));

    [Test]
    [CancelAfter(5000)]
    public void Long_texts_take_no_longer_than_they_should([Values("/a", "/", "a", "?", "://", "://a:", "&a=")] string part, CancellationToken cancelToken)
    {
        var text = string.Concat(Enumerable.Repeat(part, 100_000)) + "=1@";
        var work = Task.Run(() => RequestUrlRedactor.RedactUrlsIn(text), cancelToken);
        Assert.That(work.Wait(4000, cancelToken), Is.True);
    }

    [TestCase("/books/5", "/books/5")]
    [TestCase("/a\r\nFake line", "/a%0D%0AFake%20line")]
    [TestCase("/cb?token=hidden", "/cb%3Ftoken=***")]
    [TestCase("/x?a=b c&token=hidden", "/x%3Fa=b%20c&token=***")]
    [TestCase("/to/https://user:hidden@b.example", "/to/https://user:***@b.example")]
    [TestCase("", "")]
    public void A_path_cannot_write_a_line_of_its_own(string path, string expected)
    {
        var request = new DefaultHttpContext().Request;
        (request.Scheme, request.Host, request.PathBase, request.Path) = ("https", new HostString("a.example"), "/app", path);
        request.QueryString = new QueryString("?token=hidden&a=1");
        Assert.That(RequestUrlRedactor.FormatForLog(request), Is.EqualTo($"https://a.example/app{expected}?token=***&a=1"));
    }

    // Kestrel lets these through in a query. In a terminal, they write over a line or change how it looks.
    [TestCase("?a=1\rFake line", "?a=1%0DFake line")]
    [TestCase("?a=1\n\u001b[2K", "?a=1%0A%1B[2K")]
    [TestCase("?a=1\u2028b", "?a=1%E2%80%A8b")]
    [TestCase("?token=hid\rden&a=\u00e9", "?token=***&a=\u00e9")]
    public void A_query_cannot_write_a_line_of_its_own(string query, string expected)
    {
        var request = new DefaultHttpContext().Request;
        (request.Scheme, request.Host, request.Path, request.QueryString) = ("https", new HostString("a.example"), "/b", new QueryString(query));
        Assert.That(RequestUrlRedactor.FormatForLog(request), Is.EqualTo($"https://a.example/b{expected}"));
    }

    [TestCase("a\nFake=line", "a%0AFake=line")]
    [TestCase("a\u001b[2K", "a%1B[2K")]
    [TestCase("/a?token=hid\u000bden", "/a?token=***")]
    [TestCase("text/html,\t\"quoted\" \u00e9", "text/html,\t\"quoted\" \u00e9")]
    public void A_header_cannot_write_a_line_of_its_own(string value, string expected) =>
        Assert.That(RequestHeaderRedactor.Format(new HeaderDictionary { ["X-Text"] = value }), Is.EqualTo($"X-Text={expected}"));

    [Test]
    public void The_enricher_looks_into_every_kind_of_value()
    {
        var sink = new EventSink();
        using var log = new LoggerConfiguration().Enrich.With<RequestUrlRedactingEnricher>().WriteTo.Sink(sink).CreateLogger();
        const string url = "https://a.example/cb?token=hidden";
        log.Information("{Uri} {Query} {List} {Map} {@Object} {Number}", new Uri(url), new QueryString("?token=hidden"), new[] { "a", url },
            new Dictionary<string, string> { ["a"] = url }, new { Inner = new { Url = url } }, 5);
        Assert.That(sink.Events.Single().RenderMessage(), Does.Not.Contain("hidden").And.EndWith("5"));
    }

    [Test]
    public void The_enricher_cleans_the_events_of_other_libraries()
    {
        var sink = new EventSink();
        using var log = new LoggerConfiguration().Enrich.With<RequestUrlRedactingEnricher>().WriteTo.Sink(sink).CreateLogger();
        log.Information("Request starting {Path}{QueryString} {RequestPath}", "/a", "?token=hidden", "/a?token=hidden");
        log.Information("Redirecting to {Destination}: {Text}", "https://a.example/cb#access_token=hidden", "see /a?token=hidden, is 1 > 0? a=b");
        Assert.That(sink.Events[0].RenderMessage(), Does.Not.Contain("hidden").And.Contain("token=***"));
        Assert.That(sink.Events[1].RenderMessage(), Is.EqualTo(
            "Redirecting to \"https://a.example/cb#access_token=***\": \"see /a?token=*** is 1 > 0? a=b\""));
    }

    [Test]
    public void A_request_cannot_write_a_line_into_the_events_of_other_libraries()
    {
        var sink = new EventSink();
        using var log = new LoggerConfiguration().Enrich.With<RequestUrlRedactingEnricher>().WriteTo.Sink(sink).CreateLogger();
        log.Information("{Method:l} {PathBase:l}{Path:l}{QueryString:l} {RequestPath:l} {ContentType:l}",
            "G\u001bET", "/app", "/a\nFake", "?token=hid\rden&a=\t1&b=\r2", "/a\nFake", "text/\u001b[2Kplain");
        log.Information("{Text:l}", "two\nlines stay");
        Assert.That(sink.Events[0].RenderMessage(), Is.EqualTo("G%1BET /app/a%0AFake?token=***&a=\t1&b=%0D2 /a%0AFake text/%1B[2Kplain"));
        Assert.That(sink.Events[1].RenderMessage(), Is.EqualTo("two\nlines stay"));
    }

    [Test]
    public void Log_levels_can_be_changed_and_reset()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Serilog:MinimumLevel:Default"] = "debug",
            ["Serilog:MinimumLevel:Override:Microsoft"] = "Warning"
        }).Build();
        var service = new LogHelperService(configuration);
        Assert.Multiple(() =>
        {
            Assert.That(service.GetCurrentMinLevel(LogChannel.Default), Is.EqualTo(LogEventLevel.Debug));
            Assert.That(service.GetCurrentMinLevel(LogChannel.Microsoft), Is.EqualTo(LogEventLevel.Warning));
            Assert.That(service.GetCurrentMinLevel(LogChannel.System), Is.EqualTo(LogEventLevel.Debug), "as the default");
        });
        service.SetCurrentMinLevel(LogChannel.Default, LogEventLevel.Error);
        Assert.That(service.SwitchOf(LogChannel.Default).MinimumLevel, Is.EqualTo(LogEventLevel.Error));
        service.RevertToInitialConfig();
        Assert.That(service.GetCurrentMinLevel(LogChannel.Default), Is.EqualTo(LogEventLevel.Debug));
    }

    [Test]
    public void One_level_for_everything_is_understood()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Serilog:MinimumLevel"] = "Error" }).Build();
        Assert.That(Enum.GetValues<LogChannel>().Select(c => SerilogMinimumLevelReader.Read(configuration, c)), Is.All.EqualTo(LogEventLevel.Error));
    }
}
