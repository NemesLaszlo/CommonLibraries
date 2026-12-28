namespace CommonLibraries.Accounts.Services.Mail;

/// <summary>
/// Sends the emails about accounts. The library makes the links, the application writes and sends the text. Emails are sent after the
/// request was answered. When a method throws, that is logged, and the user can ask for the email again.
/// </summary>
public interface IAccountMailSender
{
    /// <summary>The page of the application that sends the <c>token</c> of its address to <c>/api/account/email/confirm</c>.</summary>
    const string ConfirmEmailPage = "/confirm-email";

    /// <summary>
    /// The page of the application that asks for a new password and sends it, with the <c>token</c> of its address, to
    /// <c>/api/account/password/reset</c>.
    /// </summary>
    const string ResetPasswordPage = "/reset-password";

    /// <summary>
    /// True when emails can be sent now, for example because a mail server is set. It is read often, so it has to answer at once.
    /// </summary>
    bool CanSend { get; }

    /// <summary>Sends the link that proves that the address belongs to the user.</summary>
    Task SendConfirmEmailAsync(AccountMail mail, CancellationToken cancelToken);

    /// <summary>Sends the link to a new password.</summary>
    Task SendResetPasswordAsync(AccountMail mail, CancellationToken cancelToken);

    /// <summary>
    /// Explains why no link comes: somebody gave this address to another account, but the account in <paramref name="mail"/> has
    /// confirmed it, and an address can belong to one account only. The answer to the request says nothing, or strangers could find out who
    /// has an account. The text should say that nothing has changed, and what to do: sign in with this user name, or, to use the address for
    /// the other account, change it here first and then ask for the link again. The link leads to the start page.
    /// </summary>
    Task SendEmailTakenAsync(AccountMail mail, CancellationToken cancelToken);
}
