using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Hosting;

namespace CommonLibraries.Accounts;

/// <summary>Tells whether emails with links can be sent now.</summary>
internal sealed class MailLinks(IHostEnvironment environment, IAccountMail? mail = null)
{
    public bool CanSend => mail?.CanSend == true;

    /// <summary>
    /// True when the address of links is known. That of the request is good enough in Development only, because a caller can
    /// forge it.
    /// </summary>
    public bool HasAddress(LoginSettings settings) => !string.IsNullOrWhiteSpace(settings.PublicUrl) || environment.IsDevelopment();

    /// <summary>Asks for both: the mail server may have been set after the start, which checks the address.</summary>
    public bool CanSendLinks(LoginSettings settings) => CanSend && HasAddress(settings);
}
