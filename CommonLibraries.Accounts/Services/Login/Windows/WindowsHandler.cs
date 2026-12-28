using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Windows;

/// <summary>
/// ASP.NET Core's own handler, which does the work, with one difference: it answers at the endpoint only. On its own it would take a
/// Windows account at every address of the application, before anything has looked whether the request comes through a proxy.
/// </summary>
internal sealed class WindowsHandler(IOptionsMonitor<NegotiateOptions> options, ILoggerFactory log, UrlEncoder url)
    : NegotiateHandler(options, log, url), IAuthenticationRequestHandler
{
    /// <summary>
    /// Reads what the browser has sent. True when Windows or Kerberos wants another step: then the answer that asks for it is written.
    /// </summary>
    public Task<bool> ContinueAsync() => HandleRequestAsync();

    // ASP.NET Core asks this at every request.
    Task<bool> IAuthenticationRequestHandler.HandleRequestAsync() => Task.FromResult(false);
}
