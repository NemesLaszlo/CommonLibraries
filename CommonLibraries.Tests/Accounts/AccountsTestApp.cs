using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using CommonLibraries.Accounts;
using CommonLibraries.Accounts.Requests;
using CommonLibraries.Accounts.Sessions;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts;

#pragma warning disable CA1711 // The suffix is from permissions of the .NET Framework, which do not exist here.
/// <summary>The permissions of an application that has two of its own.</summary>
public enum TestPermission
{
    Public,
    StockAdmin,
    StockReader,
    UserReader,
    UserAdmin,
    AuditReader,
    SuperAdmin
}
#pragma warning restore CA1711

public static class TestPermissionTree
{
    public static readonly Dictionary<TestPermission, TestPermission[]> Tree = new()
    {
        [TestPermission.Public] = [],
        [TestPermission.StockAdmin] = [TestPermission.StockReader, TestPermission.AuditReader],
        [TestPermission.StockReader] = [TestPermission.Public],
        [TestPermission.UserReader] = [TestPermission.Public],
        [TestPermission.UserAdmin] = [TestPermission.UserReader],
        [TestPermission.AuditReader] = [TestPermission.Public]
    };
}

/// <summary>Keeps the emails, and says whether some can be sent now.</summary>
public class TestMailServer
{
    public bool IsSet { get; set; }

    public bool Fails { get; set; }

    public ConcurrentQueue<(string Kind, AccountMail Mail)> Sent { get; } = [];

    public Task SendAsync(string kind, AccountMail mail)
    {
        if (Fails)
            throw new IOException("The mail server does not answer.");
        Sent.Enqueue((kind, mail));
        return Task.CompletedTask;
    }
}

public class TestMail(TestMailServer server) : IAccountMailSender
{
    public bool CanSend => server.IsSet;

    public Task SendConfirmEmailAsync(AccountMail mail, CancellationToken cancelToken) => server.SendAsync("confirm", mail);

    public Task SendResetPasswordAsync(AccountMail mail, CancellationToken cancelToken) => server.SendAsync("reset", mail);
}

[Authorize]
public class TestHub : Hub
{
    public string Echo(string text) => text;

    [Authorize(nameof(TestPermission.SuperAdmin))]
    public string ForAdministrators() => "in";
}

/// <summary>For people who are still filling in their profile.</summary>
[AllowIncompleteProfile]
public class WelcomeHub : Hub
{
    [Authorize]
    public string ForMembers() => "in";
}

/// <summary>Everybody may connect, but not call everything.</summary>
public class OpenHub : Hub
{
    [Authorize]
    public string ForMembers() => "in";

    [Authorize, AllowIncompleteProfile]
    public string ForNewMembers() => "in";
}

/// <summary>Starts an application with accounts in memory.</summary>
internal static class AccountsTestApp
{
    public const string Name = "TestShop";
    public const string Cookie = "testshop-session";

    /// <summary>The application's own codes. Two of them would not be enough to tell the errors apart in a real one.</summary>
    public static TestError MapError(AccountError error) => error switch
    {
        AccountError.NotFound => TestError.NotFound,
        AccountError.NotSignedIn => TestError.General,
        _ => TestError.InvalidInput
    };

    /// <param name="database">Holds the tables, which are made when they are missing.</param>
    /// <param name="settings">Settings, those of <c>LoginSettings</c> without the name of the section.</param>
    /// <param name="sender">The address that requests come from; none when null.</param>
    /// <param name="mail">Whether the application can send emails; null for an application without them.</param>
    /// <param name="environment">The environment.</param>
    /// <param name="log">Receives the log.</param>
    /// <param name="accounts">What the application adds to the accounts.</param>
    /// <param name="builder">Other registrations, before the accounts.</param>
    /// <param name="contentRoot">The folder of the application.</param>
    public static Task<WebApplication> StartAsync(AccountsDatabase database, Dictionary<string, string?>? settings = null, string? sender = null,
        TestMailServer? mail = null, string environment = "Production", TestLog? log = null, Action<AccountsBuilder>? accounts = null,
        Action<WebApplicationBuilder>? builder = null, string? contentRoot = null) =>
        TestApp.StartAsync(app =>
        {
            app.Configuration.AddInMemoryCollection((settings ?? []).ToDictionary(s => s.Key.StartsWith("HttpSettings:", StringComparison.Ordinal) ? s.Key : $"LoginSettings:{s.Key}", s => s.Value));
            app.AddTestControllers();
            // In Development, ASP.NET Core checks at the start that every service can be made, and one of the base services needs views.
            app.Services.AddControllersWithViews();
            app.Services.AddSignalR();
            app.Services.AddDbContext<AccountsTestDbContext>(database.Configure);
            builder?.Invoke(app);
            app.Services.Common().AddAccounts<TestError, AccountsTestDbContext, TestPermission>(app.Configuration, Name, MapError, TestPermissionTree.Tree, added =>
            {
                if (mail != null)
                {
                    app.Services.AddSingleton(mail);
                    added.SendMailWith<TestMail>();
                }
                accounts?.Invoke(added);
            });
        }, app => use(app, sender), new WebApplicationOptions { EnvironmentName = environment, ContentRootPath = contentRoot }, log, async app =>
        {
            await database.MigrateAsync();
            await app.Services.InitializeAccountsAsync();
        });

    /// <summary>Signs an account in, as a login method will. Returns the session cookie, as a browser sends it back.</summary>
    public static async Task<string> SignInAsync(this WebApplication app, Guid accountId, string? cookie = null)
    {
        using var response = await app.SendAsync(HttpMethod.Post, $"test/sign-in/{accountId}", cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    }

    /// <summary>Sends a request as a page of the application does, unless it says otherwise.</summary>
    public static async Task<HttpResponseMessage> SendAsync(this WebApplication app, HttpMethod method, string path, string? cookie = null,
        string? origin = "http://localhost", string? site = null)
    {
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(method, path);
        if (cookie != null)
            request.Headers.Add("Cookie", cookie);
        if (origin != null)
            request.Headers.Add("Origin", origin);
        if (site != null)
            request.Headers.Add("Sec-Fetch-Site", site);
        return await client.SendAsync(request);
    }

    /// <summary>Sends JSON, as a page of the application does.</summary>
    public static async Task<HttpResponseMessage> SendJsonAsync(this WebApplication app, HttpMethod method, string path, object body, string? cookie = null,
        string? host = null)
    {
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(method, path);
        request.Content = body is string text ? new StringContent(text, Encoding.UTF8, "application/json") : JsonContent.Create(body);
        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        if (cookie != null)
            request.Headers.Add("Cookie", cookie);
        request.Headers.Host = host;
        return await client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> PostAsync(this WebApplication app, string path, object body, string? cookie = null) =>
        app.SendJsonAsync(HttpMethod.Post, path, body, cookie);

    /// <summary>The session cookie of an answer, as a browser sends it back, or null.</summary>
    public static string? CookieOf(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies.Single().Split(';')[0] : null;

    public static async Task<HttpStatusCode> StatusOfAsync(this WebApplication app, string path, string? cookie = null)
    {
        using var response = await app.SendAsync(HttpMethod.Get, path, cookie);
        return response.StatusCode;
    }

    /// <summary>The body of an error, without the id of the request, which always differs.</summary>
    public static async Task<string> ErrorOfAsync(HttpResponseMessage response)
    {
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.That(body["requestId"]!.GetValue<string>(), Is.Not.Empty);
        body.Remove("requestId");
        return body.ToJsonString();
    }

    private static void use(WebApplication app, string? sender)
    {
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = sender == null ? null : IPAddress.Parse(sender);
            return next(context);
        });
        app.UsePathBase("/base");
        app.Common().UseAccounts();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.MapHub<TestHub>("/hubs/test");
        // Where nobody expects one.
        app.MapHub<TestHub>("/chat");
        app.MapHub<OpenHub>("/open");
        app.MapHub<WelcomeHub>("/welcome");
        app.MapGet("/test/own-check", async (HttpContext context, IAuthorizationService authorization) =>
            (await authorization.AuthorizeAsync(context.User, "a document", new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())).Succeeded)
            .WithMetadata(new AllowIncompleteProfileAttribute());
        app.MapGet("/seen", (HttpContext context) => $"{context.Connection.RemoteIpAddress} {context.Request.Scheme} {context.Request.Host} " +
            context.RequestServices.GetRequiredService<PublicAddress>().Of(context.Request));
        app.MapPost("/test/sign-in/{account:guid}", async (Guid account, TimeSpan? limit, HttpContext context, AccountsTestDbContext db) =>
        {
            // In a transaction, as when an account is created and signed in at once.
            await using var transaction = await db.Database.BeginTransactionAsync();
            await context.RequestServices.GetRequiredService<AccountSessions>().SignInAsync(context, account, limit);
            await transaction.CommitAsync();
        });
        app.MapGet("/test/member", () => "in").RequireAuthorization();
        app.MapGet("/test/admin", () => "in").RequireAuthorization(nameof(TestPermission.SuperAdmin));
        foreach (var permission in Enum.GetNames<TestPermission>())
            app.MapGet($"/test/needs/{permission}", () => "in").RequireAuthorization(permission);
        app.MapGet("/test/asks", (HttpContext context) => context.User.HasPermission(TestPermission.StockReader));
        app.MapGet("/test/profile", () => "in").RequireAuthorization().WithMetadata(new AllowIncompleteProfileAttribute());
        app.MapGet("/test/public", () => "in");
        app.MapPost("/test/webhook", () => "in");
        app.MapMethods("/test/basket", ["GET", "POST"], () => "in").WithMetadata(new RequireSameOriginAttribute());
    }
}
