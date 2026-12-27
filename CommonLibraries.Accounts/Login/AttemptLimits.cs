using System.Linq.Expressions;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Login;

/// <summary>
/// Counts attempts in the database, so a limit holds for all servers together. An attempt adds its row first and counts the others
/// then: of many at the same moment, never more go on than the limit allows. It uses contexts of its own, because an attempt counts
/// also when the request fails.
/// </summary>
internal sealed class AttemptLimits(IServiceScopeFactory scopes, IOptions<LoginSettings> settings, TimeProvider clock)
{
    private readonly LimitSettings _limits = settings.Value.Limits;

    /// <summary>
    /// Call it before the password is checked. The attempt counts as failed until <see cref="SucceedAsync"/>, so nobody gets around
    /// the limit by leaving before the answer.
    /// </summary>
    /// <param name="kind">Whether the name is one of the application or of the directory.</param>
    /// <param name="nameKey">The comparison form of the name, whether an account has it or not.</param>
    /// <param name="client">The client, from <see cref="ClientAddress"/>.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <returns>Null when the client has to wait. This attempt does not count then.</returns>
    public Task<AccountAttempt?> BeginLoginAsync(AccountAttemptKind kind, string nameKey, string? client, CancellationToken cancelToken) =>
        beginAsync(kind, nameKey, client, async (attempt, others) =>
            await others.Where(isSameName(attempt)).CountAsync(a => a.ClientHash == client, cancelToken) >= mostFailures(kind)
            || (kind == AccountAttemptKind.DirectoryLogin
                && await others.CountAsync(isSameName(attempt), cancelToken) >= _limits.DirectoryMaxFailuresFromAllClients)
            || await others.CountAsync(a => (a.Kind == AccountAttemptKind.LocalLogin || a.Kind == AccountAttemptKind.DirectoryLogin)
                && a.ClientHash == client, cancelToken) >= _limits.MaxFailuresPerClient, cancelToken);

    /// <summary>The password was right. Earlier typing errors of this client for this name are forgotten.</summary>
    public Task SucceedAsync(AccountAttempt attempt, CancellationToken cancelToken) =>
        ForgetAsync(attempt.Kind, attempt.NameKey!, attempt.ClientHash, cancelToken);

    /// <summary>Lets this client try this name again at once.</summary>
    public async Task ForgetAsync(AccountAttemptKind kind, string nameKey, string? client, CancellationToken cancelToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await attemptsOf(scope).Where(a => a.Kind == kind && a.NameKey == nameKey && a.ClientHash == client)
            .ExecuteDeleteAsync(cancelToken);
    }

    /// <summary>True for one failed attempt only: the one after which somebody has to wait for this name.</summary>
    public async Task<bool> ReachedLimitAsync(AccountAttempt attempt, CancellationToken cancelToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var ofName = counted(scope, attempt).Where(isSameName(attempt));
        return await isNumberAsync(ofName.Where(a => a.ClientHash == attempt.ClientHash), mostFailures(attempt.Kind))
            || (attempt.Kind == AccountAttemptKind.DirectoryLogin && await isNumberAsync(ofName, _limits.DirectoryMaxFailuresFromAllClients));

        async Task<bool> isNumberAsync(IQueryable<AccountAttempt> failures, int number) =>
            await failures.OrderBy(a => a.At).ThenBy(a => a.Id).Skip(number - 1).Select(a => (Guid?)a.Id)
                .FirstOrDefaultAsync(cancelToken) == attempt.Id;
    }

    /// <summary>Counts a registration, or a request for an email. False when the client has to wait.</summary>
    public async Task<bool> TryRequestAsync(AccountAttemptKind kind, string? client, CancellationToken cancelToken) =>
        await beginAsync(kind, null, client, async (_, others) =>
            await others.CountAsync(a => a.Kind != AccountAttemptKind.LocalLogin && a.Kind != AccountAttemptKind.DirectoryLogin
                && a.ClientHash == client, cancelToken) >= _limits.MaxRequestsPerClient, cancelToken) != null;

    private async Task<AccountAttempt?> beginAsync(AccountAttemptKind kind, string? nameKey, string? client,
        Func<AccountAttempt, IQueryable<AccountAttempt>, Task<bool>> isRefused, CancellationToken cancelToken)
    {
        var attempt = new AccountAttempt { Id = Guid.NewGuid(), Kind = kind, NameKey = nameKey, ClientHash = client, At = clock.GetUtcNow().UtcDateTime };
        await using var scope = scopes.CreateAsyncScope();
        var others = counted(scope, attempt).Where(a => a.Id != attempt.Id);
        // Most of those who have to wait are refused here, without a row.
        if (await isRefused(attempt, others))
            return null;
        var db = scope.ServiceProvider.GetRequiredService<IAccountsDbContext>();
        db.AccountAttempts.Add(attempt);
        await db.SaveChangesAsync(cancelToken);
        if (!await isRefused(attempt, others))
            return attempt;
        // Others came at the same moment. Not cancelled with the request, because a refused attempt does not count.
        await db.AccountAttempts.Where(a => a.Id == attempt.Id).ExecuteDeleteAsync(CancellationToken.None);
        return null;
    }

    private int mostFailures(AccountAttemptKind kind) =>
        kind == AccountAttemptKind.DirectoryLogin ? _limits.DirectoryMaxFailures : _limits.LocalMaxFailures;

    private IQueryable<AccountAttempt> counted(AsyncServiceScope scope, AccountAttempt attempt)
    {
        var since = attempt.At - _limits.Window;
        return attemptsOf(scope).Where(a => a.At > since);
    }

    private static DbSet<AccountAttempt> attemptsOf(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IAccountsDbContext>().AccountAttempts;

    private static Expression<Func<AccountAttempt, bool>> isSameName(AccountAttempt attempt)
    {
        var (kind, nameKey) = (attempt.Kind, attempt.NameKey);
        return a => a.Kind == kind && a.NameKey == nameKey;
    }
}
