using System.Collections.Concurrent;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Accounts.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>
/// Asks the directory again about people who are signed in, every <see cref="DirectoryLoginSettings.RecheckInterval"/>. Whoever is
/// disabled or gone there loses all sessions, also those from another login, and changed groups count here too.
/// </summary>
internal sealed class DirectoryRecheck(IServiceScopeFactory scopes, IDirectoryService directory, DirectoryStatus status,
    IOptions<LoginSettings> login, TimeProvider clock, ILogger<DirectoryRecheck> log)
{
    // After a question without an answer. So the requests of a person do not each wait for the time limit.
    private static readonly TimeSpan pause = TimeSpan.FromMinutes(1);

    private readonly DirectoryLoginSettings _settings = login.Value.Directory;
    private readonly ConcurrentDictionary<Guid, Lazy<Task<DirectoryAnswer>>> _questions = new();
    private readonly ConcurrentDictionary<Guid, DateTime> _failures = new();

    private DateTime now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Those of the accounts with which nobody may be signed in any more. Their sessions have ended then.</summary>
    /// <param name="accounts">Accounts, with their source and <see cref="Account.LastDirectoryCheck"/>.</param>
    /// <param name="cancelToken">Ends the waiting. The question itself goes on, because other requests can wait for it too.</param>
    public async Task<HashSet<Guid>> FindGoneAsync(IEnumerable<(Guid Id, AccountSource Source, DateTime? LastCheck)> accounts,
        CancellationToken cancelToken)
    {
        var due = accounts.Where(a => a.Source == AccountSource.Directory && isOver(a.LastCheck, _settings.RecheckInterval)).Distinct().ToArray();
        // All at once: when the directory hangs, the time limit of a question counts for all of them together.
        var gone = await Task.WhenAll(due.Select(async a => await isGoneAsync(a.Id, a.LastCheck, cancelToken) ? a.Id : (Guid?)null));
        return [.. gone.OfType<Guid>()];
    }

    private async Task<bool> isGoneAsync(Guid accountId, DateTime? lastCheck, CancellationToken cancelToken)
    {
        var answer = _failures.TryGetValue(accountId, out var failed) && !isOver(failed, pause)
            ? DirectoryAnswer.NoAnswer
            : await _questions.GetOrAdd(accountId, id => new Lazy<Task<DirectoryAnswer>>(() => askAsync(id))).Value.WaitAsync(cancelToken);
        if (answer == DirectoryAnswer.Found || (answer == DirectoryAnswer.NoAnswer && !isOver(lastCheck, _settings.OfflineLimit)))
            return false;
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISessionService>().EndAllAsync(accountId, CancellationToken.None);
        log.LogInformation("All sessions of account {Account} ended: {Reason}", accountId, answer switch
        {
            DirectoryAnswer.NoAnswer => "the directory has not answered for longer than LoginSettings:Directory:OfflineLimit",
            DirectoryAnswer.Disabled => "the person is disabled in the directory",
            _ => "the directory does not have the person any more"
        });
        return true;
    }

    private async Task<DirectoryAnswer> askAsync(Guid accountId)
    {
        try
        {
            var answer = await askAndSaveAsync(accountId);
            if (answer == DirectoryAnswer.NoAnswer)
                _failures[accountId] = now;
            else
                _failures.TryRemove(accountId, out _);
            return answer;
        }
        catch (Exception ex)
        {
            // The request has nothing to do with it, so it goes on. When this never works again, OfflineLimit ends the sessions.
            log.LogError(ex, "What the directory says about account {Account} could not be saved, so the account keeps what it has. It is tried " +
                "again in a minute. Check that the database can be reached, and what listens to the accounts, such as an audit", accountId);
            _failures[accountId] = now;
            return DirectoryAnswer.NoAnswer;
        }
        finally
        {
            _questions.TryRemove(accountId, out _);
        }
    }

    private async Task<DirectoryAnswer> askAndSaveAsync(Guid accountId)
    {
        // The logins of the company can have been switched off while people were signed in. Then nobody can answer for them.
        if (!status.IsEnabled)
            return DirectoryAnswer.NoAnswer;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IAccountsDbContext>();
        var id = await db.AccountLogins.Where(l => l.AccountId == accountId && l.Provider == ExternalIdentity.Directory).Select(l => l.Subject)
            .SingleOrDefaultAsync();
        var result = id == null ? new DirectoryResult(DirectoryAnswer.NotFound) : await directory.FindAsync(id);
        if (!result.IsFound)
            return result.Answer;
        await scope.ServiceProvider.GetRequiredService<IGivenPermissionService>().UpdateAsync(accountId, result.User.Permissions, CancellationToken.None);
        var checkedAt = now;
        await db.Accounts.Where(a => a.Id == accountId).ExecuteUpdateAsync(set => set.SetProperty(a => a.LastDirectoryCheck, checkedAt));
        return result.Answer;
    }

    private bool isOver(DateTime? since, TimeSpan time) => since == null || now - since.Value >= time;
}
