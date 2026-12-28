using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;

namespace CommonLibraries.Tests.Administration.LogFiles;

internal static class OpenDownload
{
    /// <summary>Returns as soon as the answer begins.</summary>
    public static async Task<HttpResponseMessage> OpenAsync(this WebApplication app, string path, string cookie)
    {
        var client = app.GetTestClient();
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", cookie);
        var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return response;
    }
}
