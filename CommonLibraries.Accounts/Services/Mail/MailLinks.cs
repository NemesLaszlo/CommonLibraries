using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Mail;

/// <summary>Tells whether emails with links can be sent now. It needs no database, because the check of the settings uses it too.</summary>
internal sealed class MailLinks(IHostEnvironment environment, IOptions<HttpSettings> http, IAccountMailSender? sender = null)
{
    public bool CanSend => sender?.CanSend == true;

    /// <summary>
    /// True when the address of links is known. That of the request is good enough in Development only, because a caller can
    /// forge it.
    /// </summary>
    public bool HasAddress => !string.IsNullOrWhiteSpace(http.Value.PublicUrl) || environment.IsDevelopment();

    /// <summary>Asks for both: the mail server may have been set after the start, which checks the address.</summary>
    public bool CanSendLinks => CanSend && HasAddress;
}
