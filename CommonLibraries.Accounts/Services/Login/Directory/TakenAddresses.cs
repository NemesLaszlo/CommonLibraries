using CommonLibraries.Accounts.Middlewares;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Warns about people of the directory whose email address belongs to another account.</summary>
internal sealed class TakenAddresses(ILogger<TakenAddresses> log)
{
    private readonly FirstTimes _warned = new();

    /// <summary>Logs it once for the two accounts. The directory is asked again and again, and says the same each time.</summary>
    /// <param name="accountId">The account of the person, which has no address now.</param>
    /// <param name="owner">The account that has confirmed the address.</param>
    public void Log(Guid accountId, Guid owner)
    {
        if (_warned.IsFirst($"{accountId} {owner}"))
            log.LogWarning("Account {Account} has no email address and gets no emails, because account {Owner} has confirmed the address that the " +
                "directory has for this person. If it is not a shared mailbox, correct the address in the directory, or change it in the other " +
                "account. Then the next check takes it over", accountId, owner);
    }
}
