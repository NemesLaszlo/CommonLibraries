using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts;

/// <summary>Tells whether emails with links can be sent.</summary>
internal sealed class AccountMail(IOptions<LoginSettings> settings, IHostEnvironment environment, IEnumerable<IAccountMessages> messages)
{
    /// <summary>False without an address for the links too: the mail server may have been set after the start, which checks it.</summary>
    public bool CanSendLinks => messages.LastOrDefault()?.CanSend == true && HasAddress(settings.Value, environment);

    /// <summary>
    /// True when the address of links is known. That of the request is good enough in Development only, because a caller can
    /// forge it.
    /// </summary>
    public static bool HasAddress(LoginSettings settings, IHostEnvironment environment) =>
        !string.IsNullOrWhiteSpace(settings.PublicUrl) || environment.IsDevelopment();
}
