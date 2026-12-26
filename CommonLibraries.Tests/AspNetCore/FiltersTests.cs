using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CommonLibraries.AspNetCore.Filters;
using CommonLibraries.AspNetCore.RequestBuffering;
using CommonLibraries.AspNetCore.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.TestHost;

namespace CommonLibraries.Tests.AspNetCore;

public class FilterInput
{
    [Required]
    public string? Name { get; set; }
}

[ApiController]
[Route("filters")]
public class FiltersController : ControllerBase
{
    [HttpGet("ok")]
    public string Get() => "fine";

    [Route("any")]
    public string GetByAnyMethod() => "fine";

    [HttpGet("missing")]
    public string GetMissing() => throw new AppException<TestError>(TestError.NotFound, new { Id = 5 }, "There is no such book", 404);

    [HttpGet("broken")]
    public string GetBroken() => throw new InvalidOperationException("the password is 1234");

    [HttpGet("started")]
    public async Task GetStarted()
    {
        await Response.WriteAsync("half of the");
        await Response.Body.FlushAsync();
        throw new InvalidOperationException("too late");
    }

    [HttpGet("slow")]
    public Task GetSlow(CancellationToken cancelToken) => Task.Delay(Timeout.Infinite, cancelToken);

    [HttpPost("input")]
    public string? Post(FilterInput input) => input.Name;

    [HttpPost("twice")]
    [EnableRequestBuffering]
    public async Task<string> PostTwice([FromBody] FilterInput input)
    {
        Request.Body.Position = 0;
        return input.Name + await new StreamReader(Request.Body).ReadToEndAsync();
    }
}

public class FiltersTests
{
    private sealed class OrderFilter(string name) : IActionFilter
    {
        public void OnActionExecuting(ActionExecutingContext context) => context.HttpContext.Response.Headers.Append("X-Order", name);

        public void OnActionExecuted(ActionExecutedContext context)
        {
        }
    }

    private TestLog _log = null!;
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    [SetUp]
    public async Task Start()
    {
        _log = new TestLog();
        _app = await TestApp.StartAsync(b => b.AddTestControllers(), app =>
        {
            app.UseRouting();
            app.Common().UseRequestBuffering();
            app.MapControllers();
        }, log: _log);
        _client = _app.GetTestClient();
    }

    [TearDown]
    public async Task Stop()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        _log.Dispose();
    }

    [Test]
    public async Task An_application_error_becomes_its_response()
    {
        var response = await _client.GetAsync("filters/missing");
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
            Assert.That(body!["error"]!.GetValue<string>(), Is.EqualTo("NotFound"));
            Assert.That(body["message"]!.GetValue<string>(), Is.EqualTo("There is no such book"));
            Assert.That(body["details"]!["id"]!.GetValue<int>(), Is.EqualTo(5));
            Assert.That(body["requestId"]!.GetValue<string>(), Is.Not.Empty);
            Assert.That(_log.Text, Does.Contain("Warning: Request failed with status 404: There is no such book"));
        });
    }

    [Test]
    public async Task An_unexpected_error_is_logged_but_not_shown()
    {
        var response = await _client.GetAsync("filters/broken");
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(body, Does.Contain("Something went wrong").And.Not.Contain("1234"));
            Assert.That(_log.Text, Does.Contain("the password is 1234"));
        });
    }

    [Test]
    public async Task Invalid_input_never_reaches_the_action()
    {
        var response = await _client.PostAsJsonAsync("filters/input", new { });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("InvalidInput").And.Contain("Name"));
    }

    [Test]
    public void An_error_after_the_start_of_the_response_breaks_the_connection() =>
        Assert.That(async () => await _client.GetStringAsync("filters/started"), Throws.Exception);

    [Test]
    public async Task A_caller_that_leaves_is_not_an_error()
    {
        using var cancel = new CancellationTokenSource(200);
        Assert.That(async () => await _client.GetAsync("filters/slow", cancel.Token), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(() => _log.Text, Does.Contain("Request was canceled by the caller").After(5000, 20));
        Assert.That(_log.Text, Does.Not.Contain("Request failed"));
        await Task.CompletedTask;
    }

    [Test]
    public async Task Credentials_are_not_logged()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "filters/ok?access_token=hidden1&page=2");
        request.Headers.Add("Authorization", "Bearer hidden2");
        request.Headers.Add("Cookie", "id=hidden3");
        request.Headers.Add("X-Api-Key", "hidden4");
        await _client.SendAsync(request);
        // The lines of this library; ASP.NET Core's own are covered by the Serilog enricher.
        var lines = _log.Text.Split('\n').Where(l => !l.Contains("Request starting HTTP") && !l.Contains("Request finished HTTP")).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(string.Join("\n", lines), Does.Not.Contain("hidden"));
            Assert.That(lines, Has.Some.Contains("access_token=***&page=2"));
        });
    }

    [Test]
    public async Task A_method_cannot_write_a_line_of_its_own()
    {
        // The test server takes any method. In an application, X-HTTP-Method-Override can set one like this.
        await _app.GetTestServer().SendAsync(context =>
        {
            context.Request.Method = "GET\u001b[2K";
            context.Request.Path = "/filters/any";
        });
        Assert.That(_log.Text, Does.Contain("Request starting on GET%1B[2K http"));
    }

    [Test]
    public async Task A_buffered_body_can_be_read_twice()
    {
        var response = await _client.PostAsJsonAsync("filters/twice", new { Name = "Ada" });
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Ada{"));
    }

    [Test]
    public async Task Without_a_handler_unexpected_errors_go_on()
    {
        await using var app = await TestApp.StartAsync(b =>
        {
            b.AddTestControllers();
            b.Services.Common().AddMvcFilters(new RequestFilterSettings());
        }, a => a.MapControllers());
        using var client = app.GetTestClient();
        Assert.That(async () => await client.GetAsync("filters/broken"), Throws.InvalidOperationException);
    }

    [Test]
    public async Task Extra_filters_run_at_their_position()
    {
        await using var app = await TestApp.StartAsync(b =>
        {
            b.AddTestControllers();
            b.Services.Common().AddMvcFilters(f => f
                .SetSystemFilters([SystemFilter.ExceptionHandling])
                .AddExtraFilter(new OrderFilter("last"), FilterPosition.End)
                .AddExtraFilter(new OrderFilter("first"), FilterPosition.Start));
        }, a => a.MapControllers());
        using var client = app.GetTestClient();
        var response = await client.GetAsync("filters/ok");
        Assert.That(response.Headers.GetValues("X-Order"), Is.EqualTo(["first", "last"]));
    }
}
