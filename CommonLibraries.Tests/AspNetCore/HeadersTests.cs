using CommonLibraries.AspNetCore.Cors;
using CommonLibraries.AspNetCore.Cors.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Tests.AspNetCore;

public class HeadersTests
{
    [AttributeUsage(AttributeTargets.Method)]
    private sealed class PartnerAttribute : Attribute, ICorsMetadata
    {
    }

    private sealed class PartnerHandler : CorsHandler<PartnerAttribute>
    {
        public override Task<CorsHeaders> Process(HttpContext context, CorsHeaders defaultSettings) =>
            Task.FromResult(new CorsHeaders { AllowOrigins = ["https://partner.example"], AllowMethods = ["PUT"] });
    }

    private static Task<WebApplication> startCors(Action<CorsHeaders> configure) => TestApp.StartAsync(
        b => b.Services.Common().AddCors(cors =>
        {
            cors.SetDefault(configure);
            cors.AddCustomHandler<PartnerHandler, PartnerAttribute>();
        }),
        app =>
        {
            app.UseRouting();
            app.Common().UseCors();
            app.MapGet("/", () => "home");
            app.MapMethods("/options", ["OPTIONS"], () => "own answer");
            app.MapPut("/partner", [Partner] () => "partner");
        });

    private static async Task<Dictionary<string, string>> send(WebApplication app, HttpMethod method, string path, string origin)
    {
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Origin", origin);
        if (method == HttpMethod.Options)
        {
            request.Headers.Add("Access-Control-Request-Method", "PUT");
            request.Headers.Add("Access-Control-Request-Headers", "content-type, x-a");
        }
        var response = await client.SendAsync(request);
        var headers = response.Headers.ToDictionary(h => h.Key, h => string.Join(", ", h.Value));
        headers["Status"] = ((int)response.StatusCode).ToString();
        return headers;
    }

    [Test]
    public async Task Only_a_listed_origin_is_allowed_and_only_its_own_name_is_sent()
    {
        await using var app = await startCors(c => { c.AllowOrigins = ["https://a.example", "https://b.example"]; c.AllowCredentials = true; });
        var allowed = await send(app, HttpMethod.Get, "/", "https://b.example");
        var refused = await send(app, HttpMethod.Get, "/", "https://evil.example");
        Assert.Multiple(() =>
        {
            Assert.That(allowed["Access-Control-Allow-Origin"], Is.EqualTo("https://b.example"));
            Assert.That(allowed["Access-Control-Allow-Credentials"], Is.EqualTo("true"));
            Assert.That(allowed["Vary"], Is.EqualTo("Origin"));
            Assert.That(refused.Keys, Has.None.StartsWith("Access-Control"));
            Assert.That(refused["Vary"], Is.EqualTo("Origin"));
        });
    }

    [Test]
    public async Task Any_origin_never_gets_credentials()
    {
        await using var app = await startCors(c => { c.AllowOrigins = ["*"]; c.AllowCredentials = true; });
        var headers = await send(app, HttpMethod.Get, "/", "https://a.example");
        Assert.That(headers["Access-Control-Allow-Origin"], Is.EqualTo("*"));
        Assert.That(headers, Does.Not.ContainKey("Access-Control-Allow-Credentials"));
    }

    [Test]
    public async Task A_preflight_request_is_answered_at_once()
    {
        await using var app = await startCors(c => { c.AllowOrigins = ["https://a.example"]; c.AllowMethods = ["PUT", "DELETE"]; c.AllowHeaders = ["X-A"]; });
        var headers = await send(app, HttpMethod.Options, "/", "https://a.example");
        Assert.Multiple(() =>
        {
            Assert.That(headers["Status"], Is.EqualTo("204"));
            Assert.That(headers["Access-Control-Allow-Methods"], Is.EqualTo("PUT, DELETE"));
            Assert.That(headers["Access-Control-Allow-Headers"], Is.EqualTo("X-A"));
            Assert.That(headers["Access-Control-Max-Age"], Is.EqualTo("3600"));
        });
    }

    [Test]
    public async Task An_attribute_selects_other_rules_also_for_the_preflight_request()
    {
        await using var app = await startCors(c => c.AllowOrigins = ["https://a.example"]);
        var preflight = await send(app, HttpMethod.Options, "/partner", "https://partner.example");
        var call = await send(app, HttpMethod.Put, "/partner", "https://partner.example");
        var other = await send(app, HttpMethod.Get, "/", "https://partner.example");
        Assert.Multiple(() =>
        {
            Assert.That(preflight["Access-Control-Allow-Methods"], Is.EqualTo("PUT"));
            Assert.That((call["Status"], call["Access-Control-Allow-Origin"]), Is.EqualTo(("200", "https://partner.example")));
            Assert.That(other, Does.Not.ContainKey("Access-Control-Allow-Origin"));
        });
    }

    [Test]
    public async Task Everything_allowed_also_works_with_credentials()
    {
        await using var app = await startCors(c => (c.AllowOrigins, c.AllowMethods, c.AllowHeaders, c.AllowCredentials) = (["https://a.example"], ["*"], ["*"], true));
        var headers = await send(app, HttpMethod.Options, "/", "https://a.example");
        Assert.Multiple(() =>
        {
            Assert.That(headers["Access-Control-Allow-Methods"], Is.EqualTo("PUT"), "browsers do not accept * here");
            Assert.That(headers["Access-Control-Allow-Headers"], Is.EqualTo("content-type, x-a"));
            Assert.That(headers["Vary"], Is.EqualTo("Origin, Access-Control-Request-Method, Access-Control-Request-Headers"));
        });
    }

    [Test]
    public async Task An_options_request_that_is_not_a_preflight_reaches_the_application()
    {
        await using var app = await startCors(_ => { });
        using var client = app.GetTestClient();
        var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Options, "/options"));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("own answer"));
    }

    [Test]
    public async Task The_answer_of_an_exception_handler_has_the_headers_too()
    {
        await using var app = await TestApp.StartAsync(b =>
        {
            b.Services.Common().AddSecurityHeaders(_ => { });
            b.Services.Common().AddCors(cors => cors.SetDefault(c => c.AllowOrigins = ["https://a.example"]));
        }, a =>
        {
            a.Common().UseSecurityHeaders();
            a.UseExceptionHandler(error => error.Run(http => http.Response.WriteAsync("failed")));
            a.UseRouting();
            a.Common().UseCors();
            a.MapGet("/", string () => throw new InvalidOperationException());
        });
        var headers = await send(app, HttpMethod.Get, "/", "https://a.example");
        Assert.That((headers["Status"], headers["X-Content-Type-Options"], headers["Access-Control-Allow-Origin"]),
            Is.EqualTo(("500", "nosniff", "https://a.example")));
    }

    [Test]
    public void Merged_rules_allow_what_either_allows()
    {
        var merged = new CorsHeaders { AllowOrigins = ["a"], AllowMethods = ["GET"] }
            .Merge(new CorsHeaders { AllowOrigins = ["b"], AllowMethods = ["*"], AllowHeaders = ["X"], MaxAgeSeconds = 5 });
        Assert.Multiple(() =>
        {
            Assert.That(merged.AllowOrigins, Is.EqualTo(["a", "b"]));
            Assert.That(merged.AllowMethods, Is.EqualTo(["*"]));
            Assert.That(merged.AllowHeaders, Is.EqualTo(["X"]));
            Assert.That(merged.MaxAgeSeconds, Is.EqualTo(5));
        });
    }

    [Test]
    public async Task Security_headers_come_from_the_configuration()
    {
        await using var app = await TestApp.StartAsync(b =>
        {
            b.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SecurityHeaders:StrictTransportSecurity:Enabled"] = "true",
                ["SecurityHeaders:StrictTransportSecurity:MaxAge"] = "30.00:00:00",
                ["SecurityHeaders:StrictTransportSecurity:IncludeSubdomains"] = "true",
                ["SecurityHeaders:Frame:Enabled"] = "true",
                ["SecurityHeaders:Frame:Value"] = "SameOrigin",
                ["SecurityHeaders:ReferrerPolicy:Enabled"] = "true",
                ["SecurityHeaders:PermissionsPolicy:Enabled"] = "true",
                ["SecurityHeaders:PermissionsPolicy:Value"] = "camera=()"
            });
            b.Services.Common().AddSecurityHeaders(b.Configuration, s => s.ContentSecurityPolicy.Enabled = true);
        }, a =>
        {
            a.Common().UseSecurityHeaders();
            a.MapGet("/", () => "home");
        });
        using var client = app.GetTestClient();
        var secure = await client.GetAsync("https://localhost/");
        var plain = await client.GetAsync("http://localhost/");
        string? value(string name) => secure.Headers.TryGetValues(name, out var values) ? values.Single() : null;
        Assert.Multiple(() =>
        {
            Assert.That(value("Strict-Transport-Security"), Is.EqualTo("max-age=2592000; includeSubDomains"));
            Assert.That(plain.Headers.Contains("Strict-Transport-Security"), Is.False);
            Assert.That(value("X-Frame-Options"), Is.EqualTo("SAMEORIGIN"));
            Assert.That(value("X-Content-Type-Options"), Is.EqualTo("nosniff"));
            Assert.That(value("Referrer-Policy"), Is.EqualTo("no-referrer"));
            Assert.That(value("Permissions-Policy"), Is.EqualTo("camera=()"));
            Assert.That(value("Content-Security-Policy"), Is.EqualTo("default-src 'self'"));
        });
    }

    [Test]
    public async Task The_nonce_of_the_policy_is_the_one_the_page_gets()
    {
        await using var app = await TestApp.StartAsync(
            b => b.Services.Common().AddSecurityHeaders(s =>
            {
                s.ContentSecurityPolicy.Enabled = true;
                s.ContentSecurityPolicy.Value = "script-src 'nonce-{nonce}'";
            }),
            a =>
            {
                a.Common().UseSecurityHeaders();
                a.MapGet("/", (HttpContext http) => http.Items[SecurityHeadersHelpers.NonceItemKey] as string);
            });
        using var client = app.GetTestClient();
        var first = await client.GetAsync("/");
        var nonce = await first.Content.ReadAsStringAsync();
        Assert.That(Convert.FromBase64String(nonce), Has.Length.EqualTo(16));
        Assert.That(first.Headers.GetValues("Content-Security-Policy").Single(), Is.EqualTo($"script-src 'nonce-{nonce}'"));
        Assert.That(await client.GetStringAsync("/"), Is.Not.EqualTo(nonce));
    }
}
