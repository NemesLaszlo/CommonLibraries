using System.Net;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Login.OAuth;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>The way to a provider and back, and everything that can go wrong on it.</summary>
[Parallelizable(ParallelScope.All)]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ProviderLoginTests : IAsyncDisposable
{
    private const string Login = "/api/account/login/google";
    private const string Callback = "/api/account/callback/google";

    private readonly StandInProvider _google = new() { Issuer = "https://accounts.google.com" };
    private ProviderTestApp _app = null!;
    private Browser _browser = null!;

    [SetUp]
    public async Task Start()
    {
        _app = await ProviderTestApp.StartAsync(ProviderTestApp.On("Google"), _google);
        _browser = _app.OpenBrowser();
    }

    public async ValueTask DisposeAsync()
    {
        _browser?.Dispose();
        if (_app != null)
            await _app.DisposeAsync();
        _google.Dispose();
    }

    [Test]
    public async Task Somebody_signs_in_and_comes_back_to_the_page_they_wanted()
    {
        var back = await signInAsync("/members?page=2#top");
        Assert.Multiple(() =>
        {
            Assert.That(back.AbsoluteUri, Is.EqualTo("https://app.example.com/members?page=2#top"));
            Assert.That(_app.Accounts.User?.Subject, Is.EqualTo("ada-1"));
            Assert.That(_app.Accounts.Session, Is.Null);
        });
    }

    [Test]
    public async Task The_provider_is_asked_for_what_is_needed_only()
    {
        var there = QueryHelpers.ParseQuery((await _browser.OpenAsync(Login)).Query).ToDictionary(q => q.Key, q => q.Value.ToString());
        Assert.Multiple(() =>
        {
            Assert.That(there.Keys, Is.EquivalentTo(new[] { "client_id", "redirect_uri", "response_type", "scope", "code_challenge", "code_challenge_method", "nonce", "state" }));
            Assert.That(there["redirect_uri"], Is.EqualTo("https://app.example.com/api/account/callback/google"));
            Assert.That(there["response_type"], Is.EqualTo("code"));
            Assert.That(there["scope"], Is.EqualTo("openid profile email"));
            Assert.That(there["code_challenge_method"], Is.EqualTo("S256"));
        });
    }

    [Test]
    public async Task People_can_choose_their_account_at_Microsoft()
    {
        using var microsoft = new StandInProvider { Issuer = "https://login.microsoftonline.com/{tenantid}/v2.0" };
        await using var app = await ProviderTestApp.StartAsync(ProviderTestApp.On("Microsoft", "TenantId=common"), microsoft);
        using var browser = app.OpenBrowser();
        Assert.That((await browser.OpenAsync("/api/account/login/microsoft")).Query, Does.Contain("&prompt=select_account"));
    }

    [Test]
    public async Task The_cookies_belong_to_the_way_back_only()
    {
        await _browser.OpenAsync(Login);
        Assert.That(_browser.SetCookies, Has.Length.EqualTo(2).And.All.Contains("path=/api/account/callback/google; secure; samesite=lax; httponly"));
        Assert.That(_browser.SetCookies, Has.All.Contains("expires="));
        await _browser.OpenAsync(_google.SignIn(await _browser.OpenAsync(Login)));
        Assert.That(_browser.SetCookies, Has.Length.EqualTo(2).And.All.Contains("expires=Thu, 01 Jan 1970").And.All.Contains("path=/api/account/callback/google"));
    }

    [Test]
    public async Task Behind_a_proxy_that_cuts_off_a_path_everything_has_the_public_address()
    {
        await using var app = await ProviderTestApp.StartAsync(ProviderTestApp.On("Google"), _google, "https://example.com/shop");
        // The proxy speaks HTTP to the application.
        using var proxy = app.OpenBrowser("http://10.1.2.3");
        var there = await proxy.OpenAsync(Login);
        Assert.Multiple(() =>
        {
            Assert.That(there.Query, Does.Contain("redirect_uri=https%3A%2F%2Fexample.com%2Fshop%2Fapi%2Faccount%2Fcallback%2Fgoogle"));
            Assert.That(proxy.SetCookies, Has.All.Contains("path=/shop/api/account/callback/google; secure"));
        });
    }

    [Test]
    public async Task On_localhost_it_works_without_https()
    {
        await using var app = await ProviderTestApp.StartAsync(ProviderTestApp.On("Google"), _google, publicUrl: null);
        using var browser = app.OpenBrowser("http://localhost:5080");
        var back = await browser.OpenAsync(_google.SignIn(await browser.OpenAsync(Login)));
        Assert.That(back.AbsoluteUri, Is.EqualTo("http://localhost:5080/"));
    }

    [TestCase("https://evil.example/")]
    [TestCase("//evil.example")]
    [TestCase("/\\evil.example")]
    [TestCase("evil.example")]
    [TestCase("@evil.example")]
    [TestCase("~/members")]
    [TestCase("javascript:alert(1)")]
    [TestCase("/members\r\nSet-Cookie: a=b")]
    [TestCase("")]
    public async Task An_address_that_is_no_path_here_leads_to_the_start_page(string address) =>
        Assert.That((await signInAsync(address)).AbsoluteUri, Is.EqualTo("https://app.example.com/"));

    [Test]
    public async Task A_path_that_is_too_long_leads_to_the_start_page() =>
        Assert.That((await signInAsync("/" + new string('a', 1000))).AbsolutePath, Is.EqualTo("/"));

    [TestCase("/.//evil.example")]
    [TestCase("/..//evil.example")]
    [TestCase("/mitglieder/münchen")]
    public async Task Every_other_path_stays_on_this_site(string path)
    {
        var back = await signInAsync(path);
        Assert.Multiple(() =>
        {
            Assert.That(back.OriginalString, Does.StartWith("https://app.example.com/").And.Matches("^[ -~]+$"));
            Assert.That(back.Host, Is.EqualTo("app.example.com"));
        });
    }

    [Test]
    public async Task Linking_keeps_the_session_that_began_it()
    {
        var session = Guid.NewGuid();
        var back = await _browser.OpenAsync(_google.SignIn(await startLinkAsync(session)));
        Assert.Multiple(() =>
        {
            Assert.That(back.AbsoluteUri, Is.EqualTo("https://app.example.com/account?tab=logins"));
            Assert.That(_app.Accounts.Session, Is.EqualTo(session));
        });
    }

    [Test]
    public async Task Linking_that_does_not_work_comes_back_to_the_page_where_it_began()
    {
        var back = await _browser.OpenAsync(_google.SignIn(await startLinkAsync(Guid.NewGuid()), "access_denied"));
        Assert.That(back.AbsoluteUri, Is.EqualTo("https://app.example.com/account?tab=logins&provider=google&error=canceled"));
    }

    [Test]
    public async Task What_the_application_refuses_is_on_the_sign_in_page()
    {
        _app.Accounts.Answer = () => ProviderLoginError.Refused;
        Assert.That((await signInAsync("/members")).AbsoluteUri,
            Is.EqualTo("https://app.example.com/login?provider=google&error=refused&returnUrl=%2Fmembers"));
    }

    [Test]
    public async Task A_failure_in_the_application_is_logged_with_its_place()
    {
        _app.Accounts.Answer = () => throw new InvalidOperationException("The database is full.");
        Assert.That((await signInAsync("/")).AbsoluteUri, Is.EqualTo("https://app.example.com/login?provider=google&error=failed"));
        Assert.That(_app.Log.Text, Does.Contain("Error: Somebody signed in with Google, but their account could not be used")
            .And.Contain("The database is full."));
    }

    [TestCase("access_denied", "canceled", "Information")]
    [TestCase("temporarily_unavailable", "unavailable", "Warning")]
    [TestCase("server_error", "unavailable", "Warning")]
    [TestCase("unauthorized_client", "refused", "Warning")]
    [TestCase("invalid_scope", "refused", "Warning")]
    public async Task When_the_provider_sends_somebody_back_with_an_error(string code, string expected, string level)
    {
        var back = await _browser.OpenAsync(_google.SignIn(await _browser.OpenAsync(Login), code));
        await assertFailedAsync(back, expected, $"{level}: ", $"it said '{code}', What the provider says. In two lines");
    }

    [TestCase("invalid_client", "refused", "the secret has probably expired")]
    [TestCase("invalid_grant", "expired", "it said 'invalid_grant'")]
    public async Task When_the_provider_refuses_the_code(string code, string expected, string line)
    {
        _google.Instead = address => Task.FromResult(address.EndsWith("/token", StringComparison.Ordinal) ? StandInProvider.Error(code) : null);
        await assertFailedAsync(await signInAsync(), expected, line);
    }

    [Test]
    public async Task When_the_answer_with_the_token_is_a_page()
    {
        _google.Instead = address => Task.FromResult(address.EndsWith("/token", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") } : null);
        await assertFailedAsync(await signInAsync(), "failed", "its answer cannot be used");
    }

    [TestCase("")]
    [TestCase("?code=code-that-no-log-has")]
    [TestCase("?code=code-that-no-log-has&state=something")]
    [TestCase("?error=access_denied&error_description=lie")]
    [TestCase("?id_token=token-that-no-log-has")]
    public async Task Without_a_state_from_here_nothing_is_believed(string query)
    {
        var back = await _browser.OpenAsync(Callback + query);
        Assert.That(back.AbsoluteUri, Does.StartWith("https://app.example.com/login?provider=google&error="));
        Assert.That(_google.Asked, Is.Empty, "the provider was asked");
        assertNothingSecret();
    }

    [Test]
    public async Task A_state_is_not_good_for_ever()
    {
        var back = _google.SignIn(await _browser.OpenAsync(Login));
        _app.Clock.Ahead = TimeSpan.FromMinutes(16);
        await assertFailedAsync(await _browser.OpenAsync(back), "expired", "Information: ", "too old");
    }

    [Test]
    public async Task A_state_is_for_one_provider_only()
    {
        await using var app = await ProviderTestApp.StartAsync(ProviderTestApp.On("Google") + ";" +
            ProviderTestApp.On("Okta", "OktaDomain=https://example.okta.com"), _google);
        using var browser = app.OpenBrowser();
        var back = _google.SignIn(await browser.OpenAsync(Login)).Replace("callback/google", "callback/okta", StringComparison.Ordinal);
        Assert.That((await browser.OpenAsync(back)).Query, Is.EqualTo("?provider=okta&error=expired"));
    }

    [Test]
    public async Task Another_browser_cannot_finish_a_login()
    {
        var back = _google.SignIn(await _browser.OpenAsync(Login));
        using var other = _app.OpenBrowser();
        await assertFailedAsync(await other.OpenAsync(back), "expired", "Information: ", "the browser has no cookie from the start");
    }

    [Test]
    public async Task A_login_works_once()
    {
        var back = _google.SignIn(await _browser.OpenAsync(Login));
        await _browser.OpenAsync(back);
        Assert.That((await _browser.OpenAsync(back)).Query, Is.EqualTo("?provider=google&error=expired"));
    }

    [TestCase(-120)]
    [TestCase(120)]
    public async Task When_the_clocks_differ_the_log_says_so(int minutes)
    {
        _google.Now = DateTime.UtcNow.AddMinutes(minutes);
        await assertFailedAsync(await signInAsync(), "failed", "Probably the clock of this server is wrong");
    }

    [TestCase(-3)]
    [TestCase(3)]
    public async Task A_small_difference_of_the_clocks_does_not_matter(int minutes)
    {
        _google.Now = DateTime.UtcNow.AddMinutes(minutes);
        Assert.That((await signInAsync()).AbsoluteUri, Is.EqualTo("https://app.example.com/"));
    }

    [TestCase("iss", "https://evil.example", "SecurityTokenInvalidIssuerException IDX10205")]
    [TestCase("aud", "another-app", "SecurityTokenInvalidAudienceException IDX10214")]
    public async Task A_token_for_somebody_else_is_refused(string claim, string value, string line)
    {
        _google.Token[claim] = value;
        await assertFailedAsync(await signInAsync(), "failed", line);
    }

    [Test]
    public async Task A_token_with_a_wrong_signature_is_refused()
    {
        _google.SignsWrongly = true;
        await assertFailedAsync(await signInAsync(), "failed", "SecurityTokenInvalidSignatureException");
    }

    [Test]
    public async Task A_new_key_of_the_provider_is_fetched()
    {
        await signInAsync();
        _google.ChangeKey();
        // The keys are fetched while the token is checked. When they come fast enough, this login works already, so they wait here.
        var fetched = new TaskCompletionSource<HttpResponseMessage?>();
        _google.Instead = address => address.EndsWith("/keys", StringComparison.Ordinal) ? fetched.Task : Task.FromResult<HttpResponseMessage?>(null);
        Assert.That((await signInAsync()).Query, Is.EqualTo("?provider=google&error=unavailable"));
        Assert.That(_app.Log.Text, Does.Contain("The new keys are being fetched"));
        fetched.SetResult(null);
        Assert.That(async () => (await signInAsync()).AbsolutePath, Is.EqualTo("/").After(10).Seconds.PollEvery(100));
    }

    [Test]
    public async Task A_token_of_another_login_is_refused()
    {
        _google.Nonce = "another";
        await assertFailedAsync(await signInAsync(), "failed", "OpenIdConnectProtocolInvalidNonceException");
    }

    [Test]
    public async Task A_provider_that_does_not_answer_stops_nothing_but_its_login()
    {
        _google.Instead = _ => throw new HttpRequestException("No such host is known.");
        Assert.That(_google.Asked, Is.Empty, "the start asked the provider");
        await assertFailedAsync(await _browser.OpenAsync(Login + "?returnUrl=/members"), "unavailable", "Warning: Nobody can sign in with Google now",
            "https://accounts.google.com/.well-known/openid-configuration cannot be read: No such host is known. Check that",
            "LoginSettings:OAuthSettings:Google");
        _google.Instead = _ => Task.FromResult<HttpResponseMessage?>(null);
        Assert.That((await signInAsync()).AbsoluteUri, Is.EqualTo("https://app.example.com/"), "it answers again");
    }

    [Test]
    public async Task A_provider_that_is_silent_lets_nobody_wait_for_the_others()
    {
        await using var app = await ProviderTestApp.StartAsync(ProviderTestApp.On("Google"), options =>
        {
            options.BackchannelHttpHandler = _google;
            options.BackchannelTimeout = TimeSpan.FromSeconds(1);
        });
        _google.Instead = async _ =>
        {
            await Task.Delay(Timeout.Infinite);
            return null;
        };
        var start = System.Diagnostics.Stopwatch.StartNew();
        var pages = await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
        {
            using var browser = app.OpenBrowser();
            return (await browser.OpenAsync(Login)).Query;
        }));
        Assert.Multiple(() =>
        {
            Assert.That(pages, Has.All.EqualTo("?provider=google&error=unavailable"));
            Assert.That(start.Elapsed, Is.LessThan(TimeSpan.FromSeconds(8)));
        });
    }

    [Test]
    public async Task A_provider_that_goes_away_during_the_login()
    {
        var back = _google.SignIn(await _browser.OpenAsync(Login));
        _google.Instead = _ => throw new HttpRequestException("Connection refused.");
        await assertFailedAsync(await _browser.OpenAsync(back), "unavailable", "Connection refused");
    }

    [Test]
    public async Task A_provider_that_is_off_is_not_asked([Values("okta", "facebook", "Google")] string name, [Values("login", "callback")] string way)
    {
        var back = await _browser.OpenAsync($"/api/account/{way}/{name}");
        Assert.Multiple(() =>
        {
            Assert.That(back.AbsoluteUri, Is.EqualTo($"https://app.example.com/login?provider={name}&error=notEnabled"));
            Assert.That(_google.Asked, Is.Empty);
        });
    }

    [Test]
    public async Task The_other_addresses_of_the_handler_do_not_exist([Values("/signout-oidc", "/signout-callback-oidc", "/")] string path)
    {
        using var client = _app.OpenClient();
        using var response = await client.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private async Task<Uri> signInAsync(string? returnUrl = null)
    {
        var there = await _browser.OpenAsync(returnUrl == null ? Login : $"{Login}?returnUrl={Uri.EscapeDataString(returnUrl)}");
        Assert.That(there.Host, Is.EqualTo("provider.example.com"), _app.Log.Text);
        var back = await _browser.OpenAsync(_google.SignIn(there));
        assertNothingSecret();
        return back;
    }

    /// <summary>Begins a link as the endpoint for it will.</summary>
    private async Task<Uri> startLinkAsync(Guid session)
    {
        var context = new DefaultHttpContext { RequestServices = _app.Services };
        var there = await _app.Services.GetRequiredService<IProviderLoginService>().StartAsync(context, "google", "/account?tab=logins", session);
        Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status200OK));
        Assert.That(context.Response.Headers.Location, Is.Empty);
        foreach (var cookie in context.Response.Headers.SetCookie)
            _browser.Cookies.SetCookies(new Uri(ProviderTestApp.Address + Callback), cookie!);
        return new Uri(there);
    }

    private Task assertFailedAsync(Uri page, string error, params string[] line)
    {
        var log = _app.Log.Text.Split('\n').Where(l => l.Contains("Google") && l.Contains("sign") && !l.StartsWith("Debug", StringComparison.Ordinal)).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(page.AbsoluteUri, Does.StartWith($"https://app.example.com/login?provider=google&error={error}"));
            Assert.That(_app.Accounts.User, Is.Null, "somebody got through");
            Assert.That(log, Has.Length.EqualTo(1), _app.Log.Text);
            foreach (var part in line)
                Assert.That(log[0], Does.Contain(part));
        });
        assertNothingSecret();
        return Task.CompletedTask;
    }

    private void assertNothingSecret() =>
        Assert.That(_app.Log.Text, Does.Not.Contain("that-no-log-has").And.Not.Contain("CfDJ8").And.Not.Contain("eyJ").And.Not.Contain("provider-login."));
}
