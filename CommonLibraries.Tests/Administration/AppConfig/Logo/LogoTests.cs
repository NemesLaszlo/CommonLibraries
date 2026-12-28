using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CommonLibraries.Administration.Services.AppConfig.Logo;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.AppConfig.Logo;

/// <summary>The logo that administrators upload and everybody sees.</summary>
public class LogoTests
{
    internal const string LogoPath = AppConfigTestApp.Path + "/logo";
    private const string Row = "Administration:App:Logo";

    private AdministrationDatabase _database = null!;
    private TestLog _log = null!;
    private TestLogoFiles _logos = null!;

    [SetUp]
    public void Start() => (_database, _log, _logos) = (new AdministrationDatabase(), new TestLog(), new TestLogoFiles());

    [TearDown]
    public async Task Stop()
    {
        _log.Dispose();
        await _database.DisposeAsync();
    }

    private Task<WebApplication> startAsync(Dictionary<string, string?>? settings = null, Action<WebApplicationBuilder>? builder = null,
        Action<WebApplication>? use = null) => AppConfigTestApp.StartAsync(_database, settings, _log, builder, use: use, logos: _logos);

    [Test]
    public async Task Everybody_sees_the_logo_that_an_administrator_uploads()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        Assert.That((await app.SettingsAsync(cookie))["logo"]!.ToJsonString(), Is.EqualTo("""{"url":null,"contentType":null,"stored":false}"""));

        var page = await uploadAsync(app, cookie, LogoTypeTests.Png);
        var url = urlOf(page)!;
        Assert.That(url, Does.Match("^/api/administration/logo/[0-9a-f]{32}\\.png$"));
        Assert.That(((long)page["version"]!, (string)page["logo"]!["contentType"]!, (bool)page["logo"]!["stored"]!), Is.EqualTo((1L, "image/png", true)));
        Assert.That(page["unknown"]!.AsArray(), Is.Empty);

        using var picture = await app.SendAsync(HttpMethod.Get, url, origin: null, site: "cross-site");
        Assert.That(picture.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await picture.Content.ReadAsByteArrayAsync(), Is.EqualTo(LogoTypeTests.Png));
        Assert.That(picture.Content.Headers.ContentType!.ToString(), Is.EqualTo("image/png"));
        Assert.That(picture.Headers.CacheControl!.ToString(), Does.Contain("public").And.Contain("max-age=31536000").And.Not.Contain("no-store"));
        Assert.That(await auditAsync(), Is.EqualTo(["LogoChanged"]));
        Assert.That(_log.Text, Does.Not.Contain("does not count"));
    }

    [Test]
    public async Task A_script_in_an_SVG_does_not_run_also_with_the_headers_of_the_application()
    {
        await using var app = await startAsync(builder: b => b.Services.Common().AddSecurityHeaders(s =>
        {
            s.ContentSecurityPolicy.Enabled = true;
            s.ContentSecurityPolicy.Value = "script-src 'unsafe-inline'";
        }), use: a => a.Common().UseSecurityHeaders());
        var cookie = await app.SignInAdministratorAsync(_database);
        var url = urlOf(await uploadAsync(app, cookie, Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")));

        using var picture = await app.SendAsync(HttpMethod.Get, url!);
        Assert.That(picture.Headers.GetValues("Content-Security-Policy"), Is.EqualTo(["default-src 'none'; style-src 'unsafe-inline'; sandbox"]));
        Assert.That(picture.Headers.GetValues("X-Content-Type-Options"), Is.EqualTo(["nosniff"]));
        Assert.That(picture.Content.Headers.ContentType!.ToString(), Is.EqualTo("image/svg+xml"));
        using var other = await app.SendAsync(HttpMethod.Get, AppConfigTestApp.Path, cookie);
        Assert.That(other.Headers.GetValues("Content-Security-Policy"), Is.EqualTo(["script-src 'unsafe-inline'"]), "the other answers have those of the application");
    }

    [Test]
    public async Task A_new_logo_takes_the_place_of_the_old_one()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        var old = urlOf(await uploadAsync(app, cookie, LogoTypeTests.Png))!;
        var url = urlOf(await uploadAsync(app, cookie, LogoTypeTests.Jpeg))!;
        Assert.That(_logos.Files.Values, Is.EqualTo(new[] { LogoTypeTests.Jpeg }), "the old file is gone");

        await checkLeadsToAsync(app, old, url);
        await checkLeadsToAsync(app, "/api/administration/logo/anything", url);
    }

    [Test]
    public async Task Another_node_has_the_new_logo_at_once()
    {
        await using var first = await startAsync();
        await using var second = await startAsync();
        var cookie = await first.SignInAdministratorAsync(_database);
        var old = urlOf(await uploadAsync(first, cookie, LogoTypeTests.Png))!;
        Assert.That(await second.StatusOfAsync(old), Is.EqualTo(HttpStatusCode.OK), "a logo that this node has never heard of");

        var url = urlOf(await uploadAsync(first, cookie, LogoTypeTests.WebP))!;
        await checkLeadsToAsync(second, old, url);
        Assert.That(await second.StatusOfAsync(url), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Without_a_logo_there_is_nothing()
    {
        await using var app = await startAsync();
        using var response = await app.SendAsync(HttpMethod.Get, $"/api/administration/logo/{Guid.NewGuid():N}.png");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Headers.CacheControl!.NoStore, Is.True);
    }

    [Test]
    public async Task A_logo_can_be_removed()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        var url = urlOf(await uploadAsync(app, cookie, LogoTypeTests.Png))!;

        var page = await removeAsync(app, cookie);
        Assert.That((bool)page["logo"]!["stored"]!, Is.False);
        Assert.That(await app.StatusOfAsync(url), Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(_logos.Files, Is.Empty);

        await removeAsync(app, cookie);
        Assert.That(await auditAsync(), Is.EqualTo(["LogoChanged", "LogoRemoved"]), "nothing to remove, nothing to write down");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task A_reset_removes_it_too(bool all)
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        await uploadAsync(app, cookie, LogoTypeTests.Png);

        var page = await app.SaveAsync(cookie, reset: all ? null : [Row], resetAll: all);
        Assert.That(urlOf(page), Is.Null);
        Assert.That(_logos.Files, Is.Empty);
        Assert.That(await _database.StoredAsync(), Is.Empty);
        Assert.That((await _database.AppConfigAuditAsync()).Single(), Does.StartWith("AppConfigReset").And.Contain(Row));
    }

    [Test]
    public async Task Other_settings_and_the_logo_do_not_touch_each_other()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        await app.SaveAsync(cookie, new() { ["PerDay"] = 9 });
        var url = urlOf(await uploadAsync(app, cookie, LogoTypeTests.Png));
        var page = await app.SaveAsync(cookie, new() { ["PerDay"] = 10 }, ["DeliverySettings:Carrier"]);
        Assert.That((urlOf(page), (int)page.Field("PerDay")["value"]!), Is.EqualTo((url, 10)));
        Assert.That(await app.StatusOfAsync(url!), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_file_that_is_no_picture_is_refused()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        await checkRefusedAsync(app, cookie, "just a text"u8.ToArray(), "PNG, JPEG, WebP and SVG");
        await checkRefusedAsync(app, cookie, [], "PNG, JPEG, WebP and SVG");
        await checkRefusedAsync(app, cookie, [.. LogoTypeTests.Png, .. new byte[512 * 1024]], "larger than 512 KB");
        Assert.That((_logos.Files.Count, (await auditAsync()).Length), Is.EqualTo((0, 0)));

        using var noVersion = await SendFileAsync(app, HttpMethod.Put, cookie, LogoPath, LogoTypeTests.Png);
        Assert.That(noVersion.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        await uploadAsync(app, cookie, [.. LogoTypeTests.Png, .. new byte[512 * 1024 - LogoTypeTests.Png.Length]]);
    }

    [Test]
    public async Task When_somebody_else_saved_first_the_old_logo_stays()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        var url = urlOf(await uploadAsync(app, cookie, LogoTypeTests.Png));

        using var upload = await SendFileAsync(app, HttpMethod.Put, cookie, $"{LogoPath}?version=0", LogoTypeTests.Jpeg);
        Assert.That(upload.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var removal = await SendFileAsync(app, HttpMethod.Delete, cookie, $"{LogoPath}?version=0");
        Assert.That(removal.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        Assert.That(urlOf(await app.SettingsAsync(cookie)), Is.EqualTo(url));
        Assert.That(_logos.Files.Values, Is.EqualTo(new[] { LogoTypeTests.Png }), "the file of the second one is gone");
    }

    [Test]
    public async Task When_the_database_fails_the_old_logo_stays()
    {
        var before = new BeforeTransaction();
        await using var app = await startAsync(builder: b => b.Services.AddDbContext<AdministrationTestDbContext>(o => o.AddInterceptors(before)));
        var cookie = await app.SignInAdministratorAsync(_database);
        var url = urlOf(await uploadAsync(app, cookie, LogoTypeTests.Png));

        before.AtCommit = () => throw new IOException("The connection is gone");
        using var upload = await SendFileAsync(app, HttpMethod.Put, cookie, $"{LogoPath}?version=1", LogoTypeTests.Jpeg);
        Assert.That(upload.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(urlOf(await app.SettingsAsync(cookie)), Is.EqualTo(url));
        Assert.That(await app.StatusOfAsync(url!), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_log.Text, Does.Contain("Warning: A new logo was perhaps not saved"));
    }

    [Test]
    public async Task When_the_files_are_away_nothing_is_saved()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        _logos.FailsToSave = true;
        using var upload = await SendFileAsync(app, HttpMethod.Put, cookie, $"{LogoPath}?version=0", LogoTypeTests.Png);
        Assert.That(upload.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(((await _database.StoredAsync()).Length, (await auditAsync()).Length), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task An_old_file_that_cannot_be_deleted_is_in_the_log()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        var old = urlOf(await uploadAsync(app, cookie, LogoTypeTests.Png))!;
        _logos.FailsToDelete = true;
        var url = urlOf(await uploadAsync(app, cookie, LogoTypeTests.Jpeg))!;
        await checkLeadsToAsync(app, old, url);
        Assert.That(_log.Text, Does.Contain($"Warning: The file {old.Split('/')[^1]} of a logo that is not used any more could not be deleted"));
    }

    [Test]
    public async Task A_file_that_is_gone_is_no_logo()
    {
        await using var app = await startAsync();
        var url = urlOf(await uploadAsync(app, await app.SignInAdministratorAsync(_database), LogoTypeTests.Png))!;
        _logos.Files.Clear();
        Assert.That(await app.StatusOfAsync(url), Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task A_job_can_use_the_logo()
    {
        await using var app = await startAsync();
        var url = urlOf(await uploadAsync(app, await app.SignInAdministratorAsync(_database), LogoTypeTests.Png));

        await using var restarted = await startAsync();
        await using var scope = restarted.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IApplicationLogoService>();
        Assert.That(service.Url, Is.EqualTo(url));
        await using var logo = await service.OpenAsync();
        Assert.That(logo!.ContentType, Is.EqualTo("image/png"));
        var content = new MemoryStream();
        await logo.Content.CopyToAsync(content);
        Assert.That(content.ToArray(), Is.EqualTo(LogoTypeTests.Png));
    }

    [Test]
    public async Task When_saved_settings_do_not_count_the_logo_can_only_be_removed()
    {
        string url;
        await using (var app = await startAsync())
            url = urlOf(await uploadAsync(app, await app.SignInAdministratorAsync(_database), LogoTypeTests.Png))!;

        await using var without = await startAsync(new() { ["Administration:Settings:UseStored"] = "false" });
        var cookie = await without.SignInAdministratorAsync(_database);
        Assert.That((await without.SettingsAsync(cookie))["logo"]!.ToJsonString(), Is.EqualTo("""{"url":null,"contentType":null,"stored":true}"""));
        Assert.That(await without.StatusOfAsync(url), Is.EqualTo(HttpStatusCode.NotFound));
        using var upload = await SendFileAsync(without, HttpMethod.Put, cookie, $"{LogoPath}?version=1", LogoTypeTests.Png);
        Assert.That(upload.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await upload.Content.ReadAsStringAsync(), Does.Contain("Administration:Settings:UseStored is false"));

        Assert.That((bool)(await removeAsync(without, cookie))["logo"]!["stored"]!, Is.False);
        Assert.That(_logos.Files, Is.Empty);
    }

    [Test]
    public async Task An_application_without_a_store_has_no_logo()
    {
        await _database.StoreAsync((Row, $"{Guid.NewGuid():N}.png"));
        await using var app = await AppConfigTestApp.StartAsync(_database);
        var cookie = await app.SignInAdministratorAsync(_database);
        var page = await app.SettingsAsync(cookie);
        Assert.That(page["logo"], Is.Null);
        Assert.That(page["unknown"]!.AsArray().Select(name => (string)name!), Is.EqualTo([Row]));
        using var upload = await SendFileAsync(app, HttpMethod.Put, cookie, $"{LogoPath}?version=0", LogoTypeTests.Png);
        Assert.That(await upload.Content.ReadAsStringAsync(), Does.Contain("This application has no place for a logo"));
        await using var scope = app.Services.CreateAsyncScope();
        Assert.That(scope.ServiceProvider.GetRequiredService<IApplicationLogoService>().Url, Is.Null);
    }

    private static string? urlOf(JsonNode page) => (string?)page["logo"]!["url"];

    private static async Task<JsonNode> uploadAsync(WebApplication app, string cookie, byte[] file) => await changeAsync(app, HttpMethod.Put, cookie, file);

    private static async Task<JsonNode> removeAsync(WebApplication app, string cookie) => await changeAsync(app, HttpMethod.Delete, cookie);

    private static async Task<JsonNode> changeAsync(WebApplication app, HttpMethod method, string cookie, byte[]? file = null)
    {
        var version = (long)(await app.SettingsAsync(cookie))["version"]!;
        using var response = await SendFileAsync(app, method, cookie, $"{LogoPath}?version={version}", file);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        return JsonNode.Parse(text)!;
    }

    /// <summary>Sends a file as a page of the application does.</summary>
    internal static async Task<HttpResponseMessage> SendFileAsync(WebApplication app, HttpMethod method, string cookie, string path, byte[]? file = null)
    {
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(method, path);
        if (file != null)
            request.Content = new ByteArrayContent(file);
        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }

    private static async Task checkRefusedAsync(WebApplication app, string cookie, byte[] file, string message)
    {
        using var response = await SendFileAsync(app, HttpMethod.Put, cookie, $"{LogoPath}?version=0", file);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain(message));
    }

    private static async Task checkLeadsToAsync(WebApplication app, string path, string url)
    {
        using var response = await app.SendAsync(HttpMethod.Get, path);
        Assert.That((response.StatusCode, response.Headers.Location?.ToString()), Is.EqualTo((HttpStatusCode.Redirect, url)));
        Assert.That(response.Headers.CacheControl!.NoStore, Is.True);
    }

    private async Task<string[]> auditAsync()
    {
        await using var db = _database.Open();
        return [.. (await db.AuditEntries.Where(e => e.Kind.StartsWith("Logo")).OrderBy(e => e.Id).ToListAsync()).Select(e => e.Kind)];
    }
}
