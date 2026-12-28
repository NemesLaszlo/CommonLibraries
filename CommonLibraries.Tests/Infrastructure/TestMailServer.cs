using System.Collections.Concurrent;
using CommonLibraries.Accounts.Services.Mail;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>Keeps the emails, and says whether some can be sent now.</summary>
public class TestMailServer
{
    public bool IsSet { get; set; }

    public bool Fails { get; set; }

    public ConcurrentQueue<(string Kind, AccountMail Mail)> Sent { get; } = [];

    public Task SendAsync(string kind, AccountMail mail)
    {
        if (Fails)
            throw new IOException("The mail server does not answer.");
        Sent.Enqueue((kind, mail));
        return Task.CompletedTask;
    }
}
