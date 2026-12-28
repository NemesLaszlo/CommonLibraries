using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;

namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>Keeps cookies as browsers do, with their path, and follows nothing by itself.</summary>
internal sealed class Browser(TestServer server, Uri address) : IDisposable
{
    private readonly HttpClient _client = new(server.CreateHandler()) { BaseAddress = address };

    public CookieContainer Cookies { get; } = new();

    /// <summary>The attributes of the cookies that the last answer set.</summary>
    public string[] SetCookies { get; private set; } = [];

    /// <summary>Opens a page and returns the address that it leads to.</summary>
    public async Task<Uri> OpenAsync(string path, CancellationToken cancelToken = default)
    {
        var target = new Uri(address, path);
        using var request = new HttpRequestMessage(HttpMethod.Get, target);
        if (Cookies.GetCookieHeader(target) is { Length: > 0 } cookies)
            request.Headers.Add("Cookie", cookies);
        using var response = await _client.SendAsync(request, cancelToken);
        SetCookies = response.Headers.TryGetValues("Set-Cookie", out var set) ? [.. set] : [];
        foreach (var cookie in SetCookies)
            Cookies.SetCookies(target, cookie);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), path);
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True, "stored by browsers or proxies");
        });
        return response.Headers.Location!;
    }

    /// <summary>Sends a request as a page of the application does, with the cookies.</summary>
    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body)
    {
        var target = new Uri(address, path);
        using var request = new HttpRequestMessage(method, target) { Content = body == null ? null : JsonContent.Create(body) };
        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        if (Cookies.GetCookieHeader(target) is { Length: > 0 } cookies)
            request.Headers.Add("Cookie", cookies);
        var response = await _client.SendAsync(request);
        foreach (var cookie in response.Headers.TryGetValues("Set-Cookie", out var set) ? set : [])
            Cookies.SetCookies(target, cookie);
        return response;
    }

    public void Dispose() => _client.Dispose();
}
