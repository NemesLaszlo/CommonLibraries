using System.Net;
using CommonLibraries.AspNetCore.Frontend;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;

namespace CommonLibraries.Tests.AspNetCore;

public class FrontendTests
{
    private string _folder = null!;
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    [SetUp]
    public async Task Start()
    {
        _folder = Directory.CreateTempSubdirectory("commonlibraries-").FullName;
        write("wwwroot/Frontend/index.html", "main page");
        write("wwwroot/Frontend/main.js", "the main script, not compressed");
        write("wwwroot/Frontend/main.js.br", "main br");
        write("wwwroot/Frontend/main.js.gz", "main gzip!");
        write("wwwroot/Frontend/other/main.js", "other script");
        write("wwwroot/Admin/index.html", "admin page");
        write("wwwroot/Admin/admin.js", "admin script");
        write("wwwroot/Reports/index.html", "reports page");
        _app = await start(s =>
        {
            s.CacheFor = TimeSpan.FromDays(1);
            s.ExtraFrontendSettings = [new ExtraFrontendSettings { UrlPrefix = "admin", RootFolder = "Admin", CacheFor = TimeSpan.FromHours(1) }];
        });
        _client = _app.GetTestClient();
    }

    [TearDown]
    public async Task Stop()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        Directory.Delete(_folder, true);
    }

    [TestCase("/", "main page")]
    [TestCase("/index.html", "main page")]
    [TestCase("/other/main.js", "other script")]
    [TestCase("/admin/", "admin page")]
    [TestCase("/admin/admin.js", "admin script")]
    [TestCase("/unknown", "fallback")]
    [TestCase("/../Admin/admin.js", "fallback")]
    public async Task Files_are_found_by_their_path(string path, string expected) =>
        Assert.That(await _client.GetStringAsync(path), Is.EqualTo(expected));

    [Test]
    public async Task A_frontend_under_a_path_needs_the_slash_for_its_own_files()
    {
        var response = await _client.GetAsync("/admin?a=1");
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/admin/?a=1"));
    }

    // An application that trusts every proxy takes the base path from the header X-Forwarded-Prefix.
    [TestCase("/shop", HttpStatusCode.Redirect, "/shop/admin/?a=1")]
    [TestCase("//evil.example", HttpStatusCode.NotFound, null)]
    public async Task The_added_slash_never_leads_to_another_site(string pathBase, HttpStatusCode status, string? location)
    {
        await using var app = await TestApp.StartAsync(
            b => b.Services.Common().AddFrontend(s => s.ExtraFrontendSettings =
                [new ExtraFrontendSettings { UrlPrefix = "admin", RootFolder = "Admin" }]),
            a =>
            {
                a.Use((context, next) =>
                {
                    context.Request.PathBase = pathBase;
                    return next(context);
                });
                a.Common().UseFrontend();
            }, new WebApplicationOptions { ContentRootPath = _folder });
        using var client = app.GetTestClient();
        var response = await client.GetAsync("/admin?a=1");
        Assert.That((response.StatusCode, response.Headers.Location?.OriginalString), Is.EqualTo((status, location)));
    }

    [TestCase("/books/5", HttpStatusCode.OK, "main page")]
    [TestCase("/admin/users/5", HttpStatusCode.OK, "admin page")]
    [TestCase("/admin/reports/5", HttpStatusCode.OK, "reports page")]
    [TestCase("/administration", HttpStatusCode.OK, "main page")]
    [TestCase("/missing.js", HttpStatusCode.NotFound, "")]
    [TestCase("/api", HttpStatusCode.OK, "api")]
    public async Task Routes_inside_a_frontend_get_its_page(string path, HttpStatusCode status, string expected)
    {
        await using var app = await TestApp.StartAsync(
            b => b.Services.Common().AddFrontend(s => s.ExtraFrontendSettings =
            [
                new ExtraFrontendSettings { UrlPrefix = "/admin/", RootFolder = "Admin" },
                new ExtraFrontendSettings { UrlPrefix = "admin/reports", RootFolder = "Reports" }
            ]),
            a =>
            {
                a.Common().UseFrontend();
                a.MapGet("/api", () => "api");
                a.MapFrontendFallback();
            }, new WebApplicationOptions { ContentRootPath = _folder });
        using var client = app.GetTestClient();
        var response = await client.GetAsync(path);
        Assert.That((response.StatusCode, await response.Content.ReadAsStringAsync()), Is.EqualTo((status, expected)));
        if (expected.EndsWith("page", StringComparison.Ordinal))
            Assert.That(response.Headers.CacheControl?.NoCache, Is.True);
    }

    [Test]
    public void Without_a_web_root_the_folder_of_the_application_is_not_served()
    {
        Directory.Delete(Path.Combine(_folder, "wwwroot"), true);
        write("appsettings.json", "{}");
        Assert.That(async () => await start(s => s.RootFolder = ""), Throws.InstanceOf<DirectoryNotFoundException>());
    }

    [TestCase("gzip, br", "br", "main br")]
    [TestCase("gzip", "gzip", "main gzip!")]
    [TestCase("br;q=0, gzip", "gzip", "main gzip!")]
    [TestCase("deflate", null, "the main script, not compressed")]
    public async Task The_smallest_accepted_file_is_sent(string accept, string? encoding, string expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/main.js");
        request.Headers.TryAddWithoutValidation("Accept-Encoding", accept);
        var response = await _client.SendAsync(request);
        Assert.Multiple(async () =>
        {
            Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo(expected));
            Assert.That(response.Content.Headers.ContentEncoding.SingleOrDefault(), Is.EqualTo(encoding));
            Assert.That(response.Headers.Vary, Is.EqualTo(["Accept-Encoding"]));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/javascript"));
        });
    }

    [Test]
    public async Task Files_are_cached_but_the_entry_page_is_not()
    {
        Assert.Multiple(async () =>
        {
            Assert.That((await _client.GetAsync("/main.js")).Headers.CacheControl?.MaxAge, Is.EqualTo(TimeSpan.FromDays(1)));
            Assert.That((await _client.GetAsync("/admin/admin.js")).Headers.CacheControl?.MaxAge, Is.EqualTo(TimeSpan.FromHours(1)));
            Assert.That((await _client.GetAsync("/")).Headers.CacheControl?.NoCache, Is.True);
        });
        await Task.CompletedTask;
    }

    [Test]
    public async Task An_unchanged_file_is_not_sent_again()
    {
        var first = await _client.GetAsync("/");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.IfModifiedSince = first.Content.Headers.LastModified;
        var second = await _client.SendAsync(request);
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.NotModified));
        Assert.That(await second.Content.ReadAsStringAsync(), Is.Empty);

        using var fromNewerVersion = new HttpRequestMessage(HttpMethod.Get, "/");
        fromNewerVersion.Headers.IfModifiedSince = first.Content.Headers.LastModified!.Value.AddDays(1);
        Assert.That((await _client.SendAsync(fromNewerVersion)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Head_requests_get_the_size_only()
    {
        var response = await _client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/"));
        Assert.That(response.Content.Headers.ContentLength, Is.EqualTo("main page".Length));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);
    }

    [Test]
    public async Task Other_methods_go_on() =>
        Assert.That(await (await _client.PostAsync("/", null)).Content.ReadAsStringAsync(), Is.EqualTo("fallback"));

    [Test]
    public void A_missing_folder_stops_the_start() =>
        Assert.That(async () => await start(s => s.RootFolder = "Nothing"), Throws.InstanceOf<DirectoryNotFoundException>());

    private Task<WebApplication> start(Action<FrontendSettings> configure) => TestApp.StartAsync(
        b => b.Services.Common().AddFrontend(configure),
        app =>
        {
            app.Common().UseFrontend();
            app.Run(http => http.Response.Body.WriteAsync("fallback"u8.ToArray()).AsTask());
        }, new WebApplicationOptions { ContentRootPath = _folder });

    private void write(string path, string content)
    {
        var file = new FileInfo(Path.Combine(_folder, path));
        file.Directory!.Create();
        File.WriteAllText(file.FullName, content);
    }
}
