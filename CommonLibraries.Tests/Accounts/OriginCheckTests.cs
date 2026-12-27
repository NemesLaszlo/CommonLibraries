using System.Net;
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
    [TestCase("POST", "test/webhook", true, "https://partner.example.com", "cross-site", true, Description = "named in HttpSettings:Cors")]
    [TestCase("POST", "test/webhook", true, Evil, "cross-site", false)]
    [TestCase("POST", "test/webhook", true, "http://localhost:5000", "same-site", false)]
    [TestCase("POST", "test/webhook", true, "null", "cross-site", false)]
    [TestCase("POST", "test/webhook", true, null, null, false)]
    [TestCase("DELETE", "api/account/sessions", true, Evil, null, false)]
    [TestCase("GET", "test/member", true, Evil, "cross-site", true, Description = "a link")]
    [TestCase("GET", "hubs/test", true, Evil, null, false)]
    [TestCase("GET", "hubs/test", true, null, "cross-site", false)]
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
    public async Task A_refusal_has_the_security_headers_of_the_application([Values] bool registered)
    {
        await using var app = await start(builder: b =>
        {
            if (registered)
                b.Services.Common().AddSecurityHeaders(_ => { });
        });
        using var response = await app.SendAsync(HttpMethod.Post, "api/account/login", null, Evil);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(response.Headers.Contains("X-Content-Type-Options"), Is.EqualTo(registered));
    }

    private Task<WebApplication> start(string? publicUrl = null, string cors = "https://partner.example.com", Action<WebApplicationBuilder>? builder = null) =>
        AccountsTestApp.StartAsync(_database, new() { ["PublicUrl"] = publicUrl }, builder: b =>
        {
            b.Configuration["HttpSettings:Cors:AllowOrigins:0"] = cors;
            b.Services.Common().AddCors(rules => rules.SetDefault(b.Configuration));
            builder?.Invoke(b);
        });
}
