using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Accounts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Mail;

internal sealed class AccountMailService(IAccountsDbContext db, IAccountTokenService tokens, MailQueue queue, PublicAddress address,
    MailLinks links, IAccountMailSender? sender = null) : IAccountMailService
{
    // One address can belong to several accounts, but nobody should get a flood of emails.
    private const int MostAccounts = 5;

    public bool CanSendLinks => links.CanSendLinks;

    public void SendConfirmation(HttpRequest request, Guid accountId)
    {
        if (CanSendLinks)
            queue.Add(new MailOrder(AccountTokenPurpose.ConfirmEmail, address.Of(request), accountId, null));
    }

    public void Send(HttpRequest request, AccountTokenPurpose purpose, string userNameOrEmail) =>
        queue.Add(new MailOrder(purpose, address.Of(request), null, ComparisonForm.Of(userNameOrEmail)));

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
