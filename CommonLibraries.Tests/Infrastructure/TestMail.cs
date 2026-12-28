using CommonLibraries.Accounts.Services.Mail;

namespace CommonLibraries.Tests.Infrastructure;

public class TestMail(TestMailServer server) : IAccountMailSender
{
    public bool CanSend => server.IsSet;

    public Task SendConfirmEmailAsync(AccountMail mail, CancellationToken cancelToken) => server.SendAsync("confirm", mail);

    public Task SendResetPasswordAsync(AccountMail mail, CancellationToken cancelToken) => server.SendAsync("reset", mail);

    public Task SendEmailTakenAsync(AccountMail mail, CancellationToken cancelToken) => server.SendAsync("taken", mail);
}
