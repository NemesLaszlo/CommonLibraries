using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Accounts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Accounts.Services.Mail;

internal sealed class AccountMailService(IAccountsDbContext db, IAccountTokenService tokens, MailQueue queue, PublicAddress address,
    MailLinks links, ILogger<AccountMailService> log, IAccountMailSender? sender = null) : IAccountMailService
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
        var accounts = accountsFor(order);
        // The oldest first: otherwise somebody could make so many accounts with the address of another person that this one gets no email.
        foreach (var account in await accounts.Where(a => !db.Accounts.Any(other => other.ReservedEmailKey == a.EmailKey && other.Id != a.Id))
            .OrderBy(a => a.Created).ThenBy(a => a.UserNameKey).Take(MostAccounts).ToArrayAsync(cancelToken))
        {
            var token = await tokens.CreateAsync(account.Id, order.Purpose, account.EmailKey, cancelToken);
            var link = $"{order.Address}{(isReset ? IAccountMailSender.ResetPasswordPage : IAccountMailSender.ConfirmEmailPage)}?token={token}";
            var mail = new AccountMail(account.Email!, account.UserName, account.DisplayName, link);
            await (isReset ? sender!.SendResetPasswordAsync(mail, cancelToken) : sender!.SendConfirmEmailAsync(mail, cancelToken));
        }
        if (!isReset)
            await explainTakenAsync(accounts, order.Address, cancelToken);
    }

    /// <summary>An address that another account has confirmed belongs to that one, so the others never get a link.</summary>
    private async Task explainTakenAsync(IQueryable<Account> accounts, string link, CancellationToken cancelToken)
    {
        // One email is enough, also when several accounts have asked with this address.
        var refused = await accounts
            .Join(db.Accounts.AsNoTracking(), a => a.EmailKey, owner => owner.ReservedEmailKey, (a, owner) => new { a.Id, a.Created, Owner = owner })
            .OrderBy(a => a.Created).FirstOrDefaultAsync(cancelToken);
        if (refused == null)
            return;
        log.LogInformation("Account {Account} cannot confirm its email address, because account {Owner} has confirmed the same one. An email " +
            "to the address explains it. When both belong to one person, the address of the other account has to be changed first; then " +
            "this one can ask for the link again", refused.Id, refused.Owner.Id);
        var owner = refused.Owner;
        await sender!.SendEmailTakenAsync(new AccountMail(owner.Email!, owner.UserName, owner.DisplayName, link), cancelToken);
    }

    private IQueryable<Account> accountsFor(MailOrder order)
    {
        var accounts = db.Accounts.AsNoTracking().Where(a => !a.Disabled && a.EmailKey != null);
        accounts = order.Purpose == AccountTokenPurpose.ResetPassword
            ? accounts.Where(a => a.Source == AccountSource.Local)
            : accounts.Where(a => a.ReservedEmailKey == null);
        var (id, key) = (order.AccountId, order.NameOrEmailKey);
        return id != null ? accounts.Where(a => a.Id == id) : accounts.Where(a => a.UserNameKey == key || a.EmailKey == key);
    }
}
