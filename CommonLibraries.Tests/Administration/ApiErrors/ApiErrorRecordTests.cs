using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CommonLibraries.Accounts;
using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.ApiErrors;

/// <summary>Which errors are written down, and what of them.</summary>
public partial class ApiErrorRecordTests
{
    private AdministrationDatabase _database = null!;
    private WebApplication _app = null!;
    private Guid _ada;
    private string _cookie = null!;

    [SetUp]
    public async Task Start()
    {
        _database = new AdministrationDatabase();
        _app = await AdministrationTestApp.StartAsync(_database, new()
        {
            ["Administration:ServerName"] = "web-1",
            ["Administration:ApiErrors:MaxPerMinute"] = "10000"
        }, use: useFailures);
        _ada = (await _database.AddAccountAsync("Ada")).Id;
        _cookie = await _app.SignInAsync(_ada);
    }

    [TearDown]
    public async Task Stop()
    {
        await _app.DisposeAsync();
        await _database.DisposeAsync();
    }

    private static void useFailures(WebApplication app)
    {
        app.UseExceptionHandler(error => error.Run(async context =>
        {
            context.Response.StatusCode = 500;
            await context.Response.WriteAsync("The answer of the application");
        }));
        app.Use((context, next) =>
        {
            // As when a proxy hands on a part of its addresses.
            context.Request.PathBase = context.Request.Headers["X-Base"].ToString();
            return next(context);
        });
        app.Use((context, next) => context.Request.Path == "/test/middleware" ? throw new FormatException("marked-exception") : next(context));
        app.MapGet("/test/too-large", string () => throw new BadHttpRequestException("marked-exception", 413));
        app.MapGet("/test/outside/{resetToken}", string (string resetToken) => throw new InvalidOperationException(resetToken));
        app.MapGet("/test/outside/not-found", string () => throw new AppException<TestError>(TestError.NotFound, "There is no such page", 404));
        app.MapGet("/test/started", async (HttpContext context) =>
        {
            await context.Response.WriteAsync("The first half");
            await context.Response.Body.FlushAsync();
            throw new InvalidOperationException();
        });
    }

    [Test]
    public async Task An_error_has_everything_but_its_details()
    {
        var before = DateTime.UtcNow.AddSeconds(-1);
        using var response = await _app.SendAsync(HttpMethod.Get, "test/failing/404?page=marked-query", _cookie);
        var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.That(answer.ToJsonString(), Does.Contain("marked-details"), "for the caller");
        var error = (await errorsAsync()).Single();
        Assert.That(error.At, Is.InRange(before, DateTime.UtcNow));
        assertIs(error, new ApiError
        {
            Status = 404,
            Code = "NotFound",
            Message = "There is no such book",
            Method = "GET",
            Path = "/test/failing/404",
            AccountId = _ada,
            Server = "web-1",
            RequestId = (string)answer["requestId"]!
        });
    }

    [TestCase("test/failing/unexpected", 500, "General", "Something went wrong", "System.InvalidOperationException")]
    [TestCase("test/failing/generic", 500, "General", "Something went wrong",
        "CommonLibraries.Tests.Administration.ApiErrors.FailingController+GenericException`1")]
    [TestCase("test/failing/many", 500, "General", "Something went wrong", "System.FormatException")]
    [TestCase("test/failing/own-form", 503, null, "This shop is closed", null)]
    [TestCase("test/middleware", 500, null, null, "System.FormatException")]
    [TestCase("test/too-large", 413, null, null, "Microsoft.AspNetCore.Http.BadHttpRequestException")]
    [TestCase("test/outside/not-found", 404, null, null, "CommonLibraries.AppException`1")]
    public async Task An_unexpected_exception_gives_its_class_and_not_its_text(string path, int status, string? code, string? message, string? type)
    {
        (await _app.SendAsync(HttpMethod.Get, path, _cookie)).Dispose();
        var error = (await errorsAsync()).Single();
        Assert.That((error.Status, error.Code, error.Message, error.ExceptionType, error.Path), Is.EqualTo((status, code, message, type, $"/{path}")));
    }

    // Anybody on the internet can cause the errors below 500.
    [TestCase("test/failing/404", false)]
    [TestCase("test/failing/499", false)]
    [TestCase("test/too-large", false)]
    [TestCase("test/outside/not-found", false)]
    [TestCase("api/administration/audit", false)]
    [TestCase("test/failing/500", true)]
    [TestCase("test/failing/unexpected", true)]
    [TestCase("test/middleware", true)]
    public async Task Of_a_visitor_only_failures_of_the_server_count(string path, bool expected)
    {
        (await _app.SendAsync(HttpMethod.Get, path)).Dispose();
        var errors = await errorsAsync();
        Assert.That(errors.Select(e => (e.Path, e.AccountId)), Is.EqualTo(expected ? [($"/{path}", (Guid?)null)] : Array.Empty<(string, Guid?)>()));
    }

    [TestCase("test/failing/built")]
    [TestCase("test/no-such-page")]
    [TestCase("api/administration/audit", Description = "without the permission")]
    [TestCase("test/failing/aborted")]
    [TestCase("test/started")]
    public async Task What_no_code_has_thrown_or_nobody_got_is_no_error(string path)
    {
        try
        {
            (await _app.SendAsync(HttpMethod.Get, path, _cookie)).Dispose();
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or IOException or InvalidOperationException)
        {
            // The connection has ended.
        }
        Assert.That(await errorsAsync(), Is.Empty);
    }

    [Test]
    public async Task The_application_answers_as_without_the_library()
    {
        using var response = await _app.SendAsync(HttpMethod.Get, "test/middleware", _cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("The answer of the application"));
    }

    [Test]
    public async Task No_credential_is_written_down()
    {
        using var client = _app.GetTestClient();
        const string query = "?access_token=marked-query-token&password=marked-query-password&name=marked-query-name";
        foreach (var (method, path) in new[]
        {
            (HttpMethod.Post, $"test/failing/invitations/marked-route-token/7{query}"),
            (HttpMethod.Post, "test/failing/invitations/marked%20route%2Ftoken/7#marked-fragment"),
            (HttpMethod.Get, $"test/outside/marked-route-token{query}"),
            (HttpMethod.Get, "test/failing/404/%3Ftoken=marked-path-token"),
            (HttpMethod.Get, $"test/failing/unexpected{query}")
        })
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Add("Cookie", [_cookie, "session=marked-cookie"]);
            request.Headers.Add("Authorization", "Bearer marked-header");
            request.Headers.Add("X-Api-Key", "marked-api-key");
            request.Headers.Add("Origin", "http://localhost");
            request.Headers.Add("X-Base", "/shop");
            if (method == HttpMethod.Post)
                request.Content = new StringContent("""{"userName":"marked-user","password":"marked-body-password"}""", null, "application/json");
            (await client.SendAsync(request)).Dispose();
        }
        var errors = await errorsAsync();
        Assert.That(errors.Select(e => e.Path), Is.EquivalentTo([
            "/shop/test/failing/invitations/***/7", "/shop/test/failing/invitations/***/7", "/shop/test/outside/***", "/shop/test/failing/unexpected"]));
        Assert.That(errors.First(e => e.Status == 502).Message, Is.EqualTo("No answer from https://shop:***@pay.example.com/cb?code=***&page=2%0D%0ATry again"));

        // Whatever administrators can read of them.
        var reader = await _app.SignInWithAsync(_database, "ErrorAuditReader");
        var everything = JsonSerializer.Serialize(errors);
        foreach (var path in errors.Select(e => $"/{e.Id}").Append("").Append("/export/csv"))
        {
            using var response = await _app.SendAsync(HttpMethod.Get, $"api/administration/api-errors{path}", reader);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            everything += await response.Content.ReadAsStringAsync();
        }
        Assert.That(everything, Does.Not.Contain("marked").IgnoreCase.And.Not.Contain(_cookie.Split('=')[1]));
    }

    [Test]
    public async Task The_errors_of_the_accounts_have_nothing_that_somebody_typed()
    {
        var endpoints = _app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.Assembly == typeof(IAccountsDbContext).Assembly).ToArray();
        var properties = endpoints.SelectMany(e => e.Metadata.GetMetadata<ControllerActionDescriptor>()!.Parameters)
            .SelectMany(p => p.ParameterType.GetProperties()).Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).Distinct();
        // An address and a password that keep the rules, and texts that break them.
        foreach (var value in new[] { "marked@example.com", "marked", new string('x', 5000) + "marked" })
        {
            var body = properties.ToDictionary(p => p, _ => value);
            foreach (var endpoint in endpoints)
            {
                var cookie = await _app.SignInAsync((await _database.AddAccountAsync($"user-{Guid.NewGuid():N}")).Id);
                var path = routeValue().Replace(endpoint.RoutePattern.RawText!, Guid.NewGuid().ToString());
                using var request = new HttpRequestMessage(new HttpMethod(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods[0]),
                    $"{path}?token=marked&email={value[..Math.Min(value.Length, 100)]}");
                request.Headers.Add("Cookie", cookie);
                request.Headers.Add("Origin", "http://localhost");
                if (request.Method != HttpMethod.Get)
                    request.Content = new StringContent(JsonSerializer.Serialize(body), null, "application/json");
                using var client = _app.GetTestClient();
                (await client.SendAsync(request)).Dispose();
            }
        }
        var errors = await errorsAsync();
        Assert.That(errors.Select(e => e.Code).Distinct().Count(), Is.GreaterThan(1));
        Assert.That(JsonSerializer.Serialize(errors), Does.Not.Contain("marked").IgnoreCase);
    }

    private static void assertIs(ApiError error, ApiError expected)
    {
        (expected.Id, expected.At) = (error.Id, error.At);
        Assert.That(JsonSerializer.Serialize(error), Is.EqualTo(JsonSerializer.Serialize(expected)));
    }

    private Task<ApiError[]> errorsAsync() => _app.StoredErrorsAsync(_database);

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex routeValue();
}
