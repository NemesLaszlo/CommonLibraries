using CommonLibraries.Accounts.Services.Login.OAuth;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>An application with logins at providers, and a browser in front of it.</summary>
internal sealed class ProviderTestApp : IAsyncDisposable
{
    public const string Address = "https://app.example.com";

    private readonly WebApplication _app;
    private readonly AccountsDatabase _database;

    private ProviderTestApp(WebApplication app, AccountsDatabase database)
    {
        _app = app;
        _database = database;
    }

    /// <summary>Who got through, and what the application answers.</summary>
    public RememberedAccounts Accounts => _app.Services.GetRequiredService<RememberedAccounts>();

    public TestLog Log { get; private init; } = null!;

    public TestClock Clock { get; private init; } = null!;

    public IServiceProvider Services => _app.Services;

    /// <param name="settings">Settings below <c>LoginSettings</c>, as <c>name=value</c> with <c>;</c> in between.</param>
    /// <param name="publicUrl">The public address, or null to take it from the requests.</param>
    /// <param name="change">Changes the options of all providers, for example where they are.</param>
    public static async Task<ProviderTestApp> StartAsync(string settings, Action<OpenIdConnectOptions> change, string? publicUrl = Address)
    {
        var database = new AccountsDatabase();
        var values = settings.Split(';').Select(s => s.Split('=', 2)).ToDictionary(s => s[0], s => (string?)s[1]);
        values["HttpSettings:PublicUrl"] = publicUrl;
        var log = new TestLog();
        var clock = new TestClock();
        var app = await AccountsTestApp.StartAsync(database, values, log: log, accounts: accounts => accounts.AllowCompanyLogins(), builder: builder =>
        {
            // Its lines have the whole address of each request. The library's own log takes the secrets out of it, see RedactionTests.
            builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting", LogLevel.None);
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddSingleton<RememberedAccounts>();
            builder.Services.AddSingleton<IProviderAccountService>(provider => provider.GetRequiredService<RememberedAccounts>());
            builder.Services.PostConfigureAll(change);
        });
        return new ProviderTestApp(app, database) { Log = log, Clock = clock };
    }

    /// <summary>One with a stand-in for its provider.</summary>
    public static Task<ProviderTestApp> StartAsync(string settings, StandInProvider provider, string? publicUrl = Address) =>
        StartAsync(settings, options => options.BackchannelHttpHandler = provider, publicUrl);

    /// <summary>The settings that switch a provider on.</summary>
    public static string On(string provider, string more = "") =>
        string.Join(';', new[] { "Enabled=true", $"AppId={StandInProvider.AppId}", $"AppSecret={StandInProvider.AppSecret}" }
            .Concat(more.Split(';', StringSplitOptions.RemoveEmptyEntries)).Select(s => $"OAuthSettings:{provider}:{s}"));

    public Browser OpenBrowser(string address = Address) => new(_app.GetTestServer(), new Uri(address));

    public HttpClient OpenClient() => _app.GetTestClient();

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _database.DisposeAsync();
        Log.Dispose();
    }
}
