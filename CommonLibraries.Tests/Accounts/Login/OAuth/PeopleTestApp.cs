using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Tests.Accounts.Login.Directory;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>An application that keeps accounts, where several people sign in with Google, each with a browser of their own.</summary>
internal sealed class PeopleTestApp : IAsyncDisposable
{
    public const string Issuer = "https://accounts.google.com";

    private readonly ProviderTestApp _app;
    private readonly PeopleAtGoogle _google;

    private PeopleTestApp(ProviderTestApp app, PeopleAtGoogle google) => (_app, _google) = (app, google);

    public WebApplication App => _app.App;

    public TestClock Clock => _app.Clock;

    public TestLog Log => _app.Log;

    /// <param name="database">Keeps the accounts.</param>
    /// <param name="settings">As in <see cref="ProviderTestApp"/>.</param>
    /// <param name="more">Other registrations.</param>
    /// <param name="directory">Answers for the directory.</param>
    public static async Task<PeopleTestApp> StartAsync(AccountsDatabase database, string settings, Action<IServiceCollection> more, StandInDirectory directory)
    {
        var google = new PeopleAtGoogle();
        var app = await ProviderTestApp.StartAsync(settings, options => options.BackchannelHttpHandler = google, database: database, more: services =>
        {
            services.AddSingleton<IDirectoryService>(directory);
            more(services);
        });
        return new PeopleTestApp(app, google);
    }

    /// <summary>Opens a browser for somebody who has an account at Google.</summary>
    public PersonsBrowser OpenBrowser(string subject, string? email = null, string? name = null) =>
        new(_app.OpenBrowser(), _google.Add(subject, email, name));

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _google.Dispose();
    }
}
