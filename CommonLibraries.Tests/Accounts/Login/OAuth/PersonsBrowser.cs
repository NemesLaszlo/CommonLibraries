using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>The browser of somebody who has an account at Google, and does what the pages of the application do.</summary>
internal sealed class PersonsBrowser(Browser browser, StandInProvider google) : IDisposable
{
    /// <summary>Signs in with Google. Returns the page of the application where the person ends.</summary>
    public async Task<string> SignInAsync() => await ComeBackAsync(await browser.OpenAsync("/api/account/login/google?returnUrl=/members"));

    /// <summary>Signs in with a name and password of the application.</summary>
    public async Task EnterAsync(string userName, string password)
    {
        using var response = await SendAsync(HttpMethod.Post, "api/account/login", new { userName, password });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    /// <summary>Links the login at Google to the account, from the page <c>/profile</c>.</summary>
    public async Task<string> LinkAsync(string? password) => await ComeBackAsync(await BeginLinkAsync(password));

    /// <summary>Returns the address of Google that the page opens.</summary>
    public async Task<Uri> BeginLinkAsync(string? password)
    {
        using var response = await SendAsync(HttpMethod.Post, "api/account/logins/google", new { password, returnUrl = "/profile" });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return new Uri((await response.Content.ReadFromJsonAsync<JsonObject>())!["url"]!.ToString());
    }

    /// <summary>Signs in at Google and comes back.</summary>
    public async Task<string> ComeBackAsync(Uri there) => (await browser.OpenAsync(google.SignIn(there))).PathAndQuery;

    /// <summary>What the application says about the signed-in user.</summary>
    public async Task<string> UserAsync()
    {
        using var response = await SendAsync(HttpMethod.Get, "api/account/me");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>The logins that the user has linked, as JSON.</summary>
    public async Task<string> LoginsAsync()
    {
        using var response = await SendAsync(HttpMethod.Get, "api/account/logins");
        return await response.Content.ReadAsStringAsync();
    }

    public async Task<HttpStatusCode> StatusOfAsync(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path);
        return response.StatusCode;
    }

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null) => browser.SendAsync(method, path, body);

    public void Dispose()
    {
        browser.Dispose();
        google.Dispose();
    }
}
