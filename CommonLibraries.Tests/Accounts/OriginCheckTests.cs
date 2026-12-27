using System.Net;
using CommonLibraries.Accounts;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Tests.Accounts;

[ApiController]
[Route("guest-basket")]
[RequireSameOrigin]
public class GuestBasketController : ControllerBase
{
    [HttpGet]
    [HttpPost]
    public string Use() => "in";
}

public class OriginCheckTests
{
    private const string Own = "http://localhost";
    private const string Evil = "https://evil.example.com";

    private AccountsDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AccountsDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    // With the session cookie
    [TestCase("POST", "test/webhook", true, Own, null, true)]
    [TestCase("POST", "test/webhook", true, null, "same-origin", true)]
    [TestCase("POST", "test/webhook", true, "https://partner.example.com", "cross-site", true, Description = "named in HttpSettings:Cors, with AllowCredentials")]
    [TestCase("POST", "test/webhook", true, Evil, "cross-site", false)]
    [TestCase("POST", "test/webhook", true, "http://localhost:5000", "same-site", false)]
    [TestCase("POST", "test/webhook", true, "null", "cross-site", false)]
    [TestCase("POST", "test/webhook", true, null, null, false)]
    [TestCase("DELETE", "api/account/sessions", true, Evil, null, false)]
    [TestCase("GET", "test/member", true, Evil, "cross-site", true, Description = "a link")]
    [TestCase("GET", "hubs/test", true, Evil, null, false)]
    [TestCase("GET", "hubs/test", true, null, "cross-site", false)]
    [TestCase("GET", "chat", true, Evil, null, false)]
    [TestCase("POST", "chat/negotiate", true, Evil, null, false)]
    [TestCase("POST", "chat/negotiate", true, Own, null, true)]
    [TestCase("POST", "hubs/test/negotiate", true, Evil, null, false)]
    [TestCase("POST", "hubs/test/negotiate", true, null, null, false)]
    // Without it
    [TestCase("POST", "test/webhook", false, Evil, "cross-site", true)]
    [TestCase("POST", "test/webhook", false, null, null, true)]
    [TestCase("POST", "api/account/login", false, Evil, null, false)]
    [TestCase("POST", "api/account/login", false, null, null, false)]
    [TestCase("GET", "api/account/methods", false, Evil, null, true)]
    [TestCase("POST", "test/basket", false, Evil, null, false)]
    [TestCase("POST", "test/basket", false, null, null, false)]
    [TestCase("POST", "test/basket", false, Own, null, true)]
    [TestCase("GET", "test/basket", false, Evil, null, true)]
    [TestCase("POST", "guest-basket", false, Evil, null, false)]
    [TestCase("POST", "guest-basket", false, null, "same-origin", true)]
    [TestCase("GET", "guest-basket", false, null, null, true)]
    public async Task Only_pages_of_the_application_use_the_cookie(string method, string path, bool signedIn, string? origin, string? site, bool allowed)
    {
        await using var app = await start();
        var cookie = signedIn ? await app.SignInAsync((await _database.AddAccountAsync()).Id) : null;
        using var response = await app.SendAsync(new HttpMethod(method), path, cookie, origin, site);
        Assert.That(response.StatusCode, allowed ? Is.EqualTo(HttpStatusCode.OK) : Is.EqualTo(HttpStatusCode.Forbidden));
        if (!allowed)
            Assert.That(await AccountsTestApp.ErrorOfAsync(response), Does.Contain("Requests from other sites are not allowed"));
    }

    // Browsers send neither header for the event stream of a page without HTTPS.
    [TestCase(null, true)]
    [TestCase("http://shop.example.com", true)]
    [TestCase("https://shop.example.com", false)]
    public async Task An_event_stream_without_headers_is_accepted_without_HTTPS(string? publicUrl, bool allowed)
    {
        await using var app = await start(publicUrl);
        var name = publicUrl?.StartsWith("https", StringComparison.Ordinal) == true ? "__Host-" + AccountsTestApp.Cookie : AccountsTestApp.Cookie;
        using var response = await app.SendAsync(HttpMethod.Get, "hubs/test", $"{name}=any", null);
        // The cookie is not valid, so whoever comes through is not signed in.
        Assert.That(response.StatusCode, Is.EqualTo(allowed ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden));
    }

    [TestCase("https://shop.example.com/app", "https://shop.example.com", true)]
    [TestCase("https://shop.example.com:8443", "https://shop.example.com:8443", true)]
    [TestCase("https://shop.example.com", Own, false)]
    [TestCase("https://b\u00fccher.example", "https://xn--bcher-kva.example", true)]
    [TestCase("http://[::1]:5080", "http://[::1]:5080", true)]
    public async Task The_public_address_counts_and_not_that_of_the_request(string publicUrl, string origin, bool allowed)
    {
        await using var app = await start(publicUrl);
        using var response = await app.SendAsync(HttpMethod.Post, "test/basket", null, origin);
        Assert.That(response.StatusCode, Is.EqualTo(allowed ? HttpStatusCode.OK : HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task A_star_in_the_CORS_settings_allows_nobody()
    {
        await using var app = await start(cors: "*");
        using var response = await app.SendAsync(HttpMethod.Post, "test/basket", null, Evil);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Another_site_of_the_settings_needs_AllowCredentials_to_use_the_cookie()
    {
        await using var app = await start(credentials: false);
        var cookie = await app.SignInAsync((await _database.AddAccountAsync()).Id);
        using var signedIn = await app.SendAsync(HttpMethod.Post, "test/webhook", cookie, "https://partner.example.com");
        Assert.That(signedIn.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var guest = await app.SendAsync(HttpMethod.Post, "test/basket", null, "https://partner.example.com");
        Assert.That(guest.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Without_the_cookie_every_site_may_connect_to_a_hub()
    {
        await using var app = await start();
        using var response = await app.SendAsync(HttpMethod.Post, "chat/negotiate", null, Evil);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), "the hub itself needs a user");
    }

    [Test]
    public async Task A_refused_origin_is_reported_once_with_the_address_that_was_expected()
    {
        using var log = new TestLog();
        await using var app = await start("https://shop.example.com", log: log);
        for (var i = 0; i < 3; i++)
            (await app.SendAsync(HttpMethod.Post, "test/basket", null, Evil)).Dispose();
        (await app.SendAsync(HttpMethod.Post, "test/basket", null, null)).Dispose();
        (await app.SendAsync(HttpMethod.Post, "test/basket", null, "https://" + new string('x', 5000))).Dispose();
        var warnings = log.Text.Split('\n').Where(l => l.StartsWith("Warning: A request was refused", StringComparison.Ordinal)).ToArray();
        Assert.That(warnings, Has.Length.EqualTo(3));
        Assert.That(warnings[0], Does.Contain($"at {Evil} and the pages of this application are at https://shop.example.com."));
        Assert.That(warnings[1], Does.Contain("an address that the browser did not name"));
        Assert.That(warnings[2], Has.Length.LessThan(1000));
    }

    [Test]
    public async Task Not_more_than_a_hundred_origins_are_reported()
    {
        using var log = new TestLog();
        await using var app = await start(log: log);
        for (var i = 0; i < 110; i++)
            (await app.SendAsync(HttpMethod.Post, "test/basket", null, $"https://{i}.example.com")).Dispose();
        Assert.That(log.Text.Split('\n').Count(l => l.StartsWith("Warning: A request was refused", StringComparison.Ordinal)), Is.EqualTo(100));
    }

    private Task<WebApplication> start(string? publicUrl = null, string cors = "https://partner.example.com", TestLog? log = null,
        bool credentials = true) =>
        AccountsTestApp.StartAsync(_database, new() { ["HttpSettings:PublicUrl"] = publicUrl }, builder: b =>
        {
            b.Configuration["HttpSettings:Cors:AllowOrigins:0"] = cors;
            b.Configuration["HttpSettings:Cors:AllowCredentials"] = credentials.ToString();
            b.Services.Common().AddCors(rules => rules.SetDefault(b.Configuration));
        }, log: log);
}
