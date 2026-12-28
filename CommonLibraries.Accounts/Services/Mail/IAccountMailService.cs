using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Mail;

/// <summary>The emails with links that prove an address or lead to a new password.</summary>
internal interface IAccountMailService
{
    /// <summary>True when emails with links can be sent now.</summary>
    bool CanSendLinks { get; }

    /// <summary>
    /// Sends the link that proves the address of an account, after the answer to the request. When another account has confirmed the
    /// address, the email explains that instead. Does nothing when no emails can be sent.
    /// </summary>
    void SendConfirmation(HttpRequest request, Guid accountId);

    /// <summary>
    /// Sends links to whoever has this user name or email address, after the answer to the request: neither the answer nor its time
    /// tells whether there is such an account.
    /// </summary>
    void Send(HttpRequest request, AccountTokenPurpose purpose, string userNameOrEmail);

    /// <summary>Sends what was ordered. Called by the queue.</summary>
    Task SendAsync(MailOrder order, CancellationToken cancelToken);
}
