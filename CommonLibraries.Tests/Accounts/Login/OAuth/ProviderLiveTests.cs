using System.Net;
using CommonLibraries.Accounts.Services.Login.OAuth;
using CommonLibraries.Tests.Live;

namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>Logins at a real OpenID Connect server, which compose.yaml starts. It checks the code, PKCE and the return address itself.</summary>
[Category("Live")]
[Parallelizable(ParallelScope.All)]
public class ProviderLiveTests
{
    private const string Server = "http://127.0.0.1:34520/";
    private const string Tenant = "11111111-2222-3333-4444-555555555555";

    [OneTimeSetUp]
    public static async Task NeedServer()
    {
        LiveTests.NeedServers();
        using var client = new HttpClient();
        for (var attempt = 1; ; attempt++)
            try
            {
                using var response = await client.GetAsync($"{Server}isalive");
                response.EnsureSuccessStatusCode();
                return;
            }
            catch (HttpRequestException) when (attempt < 60)
            {
                await Task.Delay(500);
            }
    }

    [Test]
    public Task Somebody_signs_in_with_Google() => assertSignsInAsync("google", ProviderTestApp.On("Google"), "google",
        new ProviderUser("google", "https://accounts.google.com", "ada-1", "ada", "Ada Lovelace", "ada@gmail.com", true));

    [Test]
    public Task Somebody_signs_in_with_Microsoft() => assertSignsInAsync("microsoft", ProviderTestApp.On("Microsoft", $"TenantId={Tenant}"), Tenant,
        new ProviderUser("microsoft", Tenant, "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", "ada.l", "Ada Lovelace", "ada@example.com", false));

    [Test]
    public Task Somebody_signs_in_with_Okta() => assertSignsInAsync("okta", ProviderTestApp.On("Okta", "OktaDomain=https://example.okta.com"), "okta",
        new ProviderUser("okta", $"{Server}okta", "ada-3", "ada.l", "Ada Lovelace", "ada@example.com", true));

    [Test]
    public async Task A_code_works_once()
    {
        await using var app = await startAsync(ProviderTestApp.On("Google"), "google");
        using var browser = app.OpenBrowser();
        var back = await goToProviderAsync(await browser.OpenAsync("/api/account/login/google"));
        var code = back.Query.Split('&', '?').Single(p => p.StartsWith("code=", StringComparison.Ordinal));
        await browser.OpenAsync(back.AbsoluteUri);
        // The code of the first login, in the way back of a second one.
        var second = await goToProviderAsync(await browser.OpenAsync("/api/account/login/google"));
        var other = second.Query.Split('&', '?').Single(p => p.StartsWith("code=", StringComparison.Ordinal));
        var page = await browser.OpenAsync(second.AbsoluteUri.Replace(other, code, StringComparison.Ordinal));
        Assert.That(page.AbsolutePath, Is.EqualTo("/sign-in"));
        Assert.That(app.Log.Text, Does.Not.Contain(code["code=".Length..]));
    }

    private static async Task assertSignsInAsync(string name, string settings, string issuer, ProviderUser expected)
    {
        await using var app = await startAsync(settings, issuer);
        using var browser = app.OpenBrowser();
        var there = await browser.OpenAsync($"/api/account/login/{name}?returnUrl=/members");
        Assert.That(there.AbsoluteUri, Does.StartWith($"{Server}{issuer}/authorize?"));
        var back = await goToProviderAsync(there);
        Assert.That(back.AbsoluteUri, Does.StartWith($"{ProviderTestApp.Address}/api/account/callback/{name}?"));
        var page = await browser.OpenAsync(back.AbsoluteUri);
        Assert.Multiple(() =>
        {
            Assert.That(page.AbsoluteUri, Is.EqualTo($"{ProviderTestApp.Address}/members"), app.Log.Text);
            Assert.That(app.Accounts.User, Is.EqualTo(expected));
        });
    }

    private static Task<ProviderTestApp> startAsync(string settings, string issuer) => ProviderTestApp.StartAsync(settings, options =>
    {
        options.Authority = Server + issuer;
        options.RequireHttpsMetadata = false;
    });

    /// <summary>Opens the page of the provider, as the browser does. It sends the browser back at once.</summary>
    private static async Task<Uri> goToProviderAsync(Uri address)
    {
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        using var response = await client.GetAsync(address);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        return response.Headers.Location!;
    }
}
