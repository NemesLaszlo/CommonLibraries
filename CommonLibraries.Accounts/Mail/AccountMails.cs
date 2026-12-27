using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Requests;
using CommonLibraries.Accounts.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Mail;

/// <summary>An email to send. It names no account when it was asked for with a name or an address, because there may be none.</summary>
/// <param name="Purpose">What the link in the email is for.</param>
/// <param name="Address">The public address of the application, for the link.</param>
/// <param name="AccountId">The account, when it is known.</param>
/// <param name="NameOrEmailKey">Otherwise the comparison form of a user name or an email address.</param>
internal sealed record MailOrder(AccountTokenPurpose Purpose, string Address, Guid? AccountId, string? NameOrEmailKey);

/// <summary>The emails with links that prove an address or lead to a new password.</summary>
internal sealed class AccountMails(IAccountsDbContext db, AccountTokens tokens, MailQueue queue, PublicAddress address, MailLinks links,
    IAccountMailSender? sender = null)
{
    // One address can belong to several accounts, but nobody should get a flood of emails.
    private const int MostAccounts = 5;

    /// <summary>True when emails with links can be sent now.</summary>
    public bool CanSendLinks => links.CanSendLinks;

    /// <summary>
    /// Sends the link that proves the address of an account, after the answer to the request. Does nothing when no emails can be
    /// sent.
    /// </summary>
    public void SendConfirmation(HttpRequest request, Guid accountId)
    {
        if (CanSendLinks)
            queue.Add(new MailOrder(AccountTokenPurpose.ConfirmEmail, address.Of(request), accountId, null));
    }

    /// <summary>
    /// Sends links to whoever has this user name or email address, after the answer to the request: neither the answer nor its time
    /// tells whether there is such an account.
    /// </summary>
    public void Send(HttpRequest request, AccountTokenPurpose purpose, string userNameOrEmail) =>
        queue.Add(new MailOrder(purpose, address.Of(request), null, ComparisonForm.Of(userNameOrEmail)));

    /// <summary>Sends what was ordered. Called by the queue.</summary>
    public async Task SendAsync(MailOrder order, CancellationToken cancelToken)
    {
        if (!CanSendLinks)
            return;
        var isReset = order.Purpose == AccountTokenPurpose.ResetPassword;
        foreach (var account in await accountsFor(order).ToArrayAsync(cancelToken))
        {
            var token = await tokens.CreateAsync(account.Id, order.Purpose, account.EmailKey, cancelToken);
            var link = $"{order.Address}{(isReset ? IAccountMailSender.ResetPasswordPage : IAccountMailSender.ConfirmEmailPage)}?token={token}";
            var mail = new AccountMail(account.Email!, account.UserName, account.DisplayName, link);
            await (isReset ? sender!.SendResetPasswordAsync(mail, cancelToken) : sender!.SendConfirmEmailAsync(mail, cancelToken));
        }
    }

    private IQueryable<Account> accountsFor(MailOrder order)
    {
        // An address that another account has confirmed belongs to that one, so the others get nothing.
        var accounts = db.Accounts.AsNoTracking().Where(a => !a.Disabled && a.EmailKey != null
            && !db.Accounts.Any(other => other.ReservedEmailKey == a.EmailKey && other.Id != a.Id));
        accounts = order.Purpose == AccountTokenPurpose.ResetPassword
            ? accounts.Where(a => a.Source == AccountSource.Local)
            : accounts.Where(a => a.ReservedEmailKey == null);
        var (id, key) = (order.AccountId, order.NameOrEmailKey);
        accounts = id != null ? accounts.Where(a => a.Id == id) : accounts.Where(a => a.UserNameKey == key || a.EmailKey == key);
        return accounts.OrderBy(a => a.UserNameKey).Take(MostAccounts);
    }
}
