using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

/// <summary>What tests of the directory's accounts need: a database, a directory, and applications that use both.</summary>
internal sealed class DirectoryTestApp(DatabaseEngine engine = DatabaseEngine.Sqlite) : IAsyncDisposable
{
    public static readonly DirectoryPermission ReaderByGroup = new("StockReader", AccountPermissionSource.Directory);
    public static readonly DirectoryPermission AdminByGroup = new("SuperAdmin", AccountPermissionSource.Directory);
    public static readonly DirectoryPermission AdminByName = new("SuperAdmin", AccountPermissionSource.Settings);

    public AccountsDatabase Database { get; } = new(engine);

    public StandInDirectory Directory { get; } = new();

    public BrokenAudit Broken { get; } = new();

    public TestClock Clock { get; } = new();

    /// <summary>Happens before the next transaction of the applications that were started with <c>race</c>.</summary>
    public BeforeTransaction Race { get; } = new();

    public TestLog Log { get; } = new();

    /// <summary>Starts a server.</summary>
    /// <param name="settings">Settings below <c>LoginSettings</c>, besides those of the directory.</param>
    /// <param name="done">True when there was an administrator before.</param>
    /// <param name="race">True to do <see cref="Race"/> here.</param>
    /// <param name="sender">The address that requests come from.</param>
    /// <param name="directory">The settings of a real directory, to ask that one and not <see cref="Directory"/>.</param>
    /// <param name="more">Registrations after those of the library, so these count.</param>
    /// <param name="mail">Where emails go. Without it the application sends none.</param>
    public async Task<WebApplication> StartAsync(Dictionary<string, string?>? settings = null, bool done = true, bool race = false, string? sender = null,
        DirectoryLoginSettings? directory = null, Action<IServiceCollection>? more = null, TestMailServer? mail = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Directory:Enabled"] = "true",
            // Nobody listens there, so the check at the start ends at once.
            ["Directory:Host"] = "127.0.0.1",
            ["Directory:Port"] = "1",
            ["Directory:LdapRoot"] = "DC=example",
            ["Directory:User"] = "reader",
            ["Directory:Password"] = "hidden"
        };
        foreach (var (name, value) in settings ?? [])
            values[name] = value;
        IServiceCollection services = null!;
        var app = await AccountsTestApp.StartAsync(Database, values, sender, mail, log: Log, accounts: accounts =>
        {
            accounts.AllowCompanyLogins();
            // After those of the library, so these count.
            if (directory == null)
                services.AddSingleton<IDirectoryService>(Directory);
            else
                services.Configure<LoginSettings>(s => s.Directory = directory);
            more?.Invoke(services);
        }, builder: builder =>
        {
            services = builder.Services;
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton(Broken);
            services.AddScoped<IAccountEvents, WrittenEvents>();
            if (race)
                services.ConfigureDbContext<AccountsTestDbContext>(o => o.AddInterceptors(Race));
        });
        if (done)
            await finishSetupAsync();
        return app;
    }

    public static Task<HttpResponseMessage> SignInAsync(WebApplication app, string name, string password = StandInDirectory.Password) =>
        app.PostAsync("api/account/login/directory", new { userName = name, password });

    /// <summary>Signs in, and returns the session cookie with what the answer says about the user.</summary>
    public static async Task<(string Cookie, JsonObject User)> EnterAsync(WebApplication app, string name, string password = StandInDirectory.Password)
    {
        using var response = await SignInAsync(app, name, password);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        return (AccountsTestApp.CookieOf(response)!, (await response.Content.ReadFromJsonAsync<JsonObject>())!);
    }

    /// <summary>What the listeners heard, in the order of the alphabet.</summary>
    public async Task<string[]> EventsAsync()
    {
        await using var db = Database.Open();
        return [.. (await db.Members.Select(m => m.City).ToArrayAsync()).Order(StringComparer.Ordinal)];
    }

    /// <summary>The permissions of an account, with their sources.</summary>
    public async Task<string[]> PermissionsOfAsync(string userName)
    {
        await using var db = Database.Open();
        var key = ComparisonForm.Of(userName);
        var permissions = await db.AccountPermissions.Where(p => db.Accounts.Any(a => a.Id == p.AccountId && a.UserNameKey == key)).ToArrayAsync();
        return [.. permissions.Select(p => $"{p.Permission} by {p.Source}").Order(StringComparer.Ordinal)];
    }

    public async ValueTask DisposeAsync()
    {
        await Database.DisposeAsync();
        Log.Dispose();
    }

    private async Task finishSetupAsync()
    {
        await using var db = Database.Open();
        if (!await db.AccountStates.AnyAsync(s => s.Name == AccountState.SetupDone))
            await Database.AddAsync(new AccountState { Name = AccountState.SetupDone });
    }
}
