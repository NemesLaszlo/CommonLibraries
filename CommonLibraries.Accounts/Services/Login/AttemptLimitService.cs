using System.Linq.Expressions;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login;

internal sealed class AttemptLimitService(IServiceScopeFactory scopes, IOptions<LoginSettings> settings, TimeProvider clock)
    : IAttemptLimitService
{
    private readonly LimitSettings _limits = settings.Value.Limits;

    public Task<AccountAttempt?> BeginLoginAsync(AccountAttemptKind kind, string nameKey, string? client, CancellationToken cancelToken) =>
        beginAsync(kind, nameKey, client, async (attempt, others) =>
            await others.Where(isSameName(attempt)).CountAsync(a => a.ClientHash == client, cancelToken) >= mostFailures(kind)
            || (kind == AccountAttemptKind.DirectoryLogin
                && await others.CountAsync(isSameName(attempt), cancelToken) >= _limits.DirectoryMaxFailuresFromAllClients)
            || await others.CountAsync(a => (a.Kind == AccountAttemptKind.LocalLogin || a.Kind == AccountAttemptKind.DirectoryLogin)
                && a.ClientHash == client, cancelToken) >= _limits.MaxFailuresPerClient, cancelToken);

    public Task SucceedAsync(AccountAttempt attempt, CancellationToken cancelToken) =>
        ForgetAsync(attempt.Kind, attempt.NameKey!, attempt.ClientHash, cancelToken);

    public async Task TakeBackAsync(AccountAttempt attempt, CancellationToken cancelToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await attemptsOf(scope).Where(a => a.Id == attempt.Id).ExecuteDeleteAsync(cancelToken);
    }

    public async Task ForgetAsync(AccountAttemptKind kind, string nameKey, string? client, CancellationToken cancelToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await attemptsOf(scope).Where(a => a.Kind == kind && a.NameKey == nameKey && a.ClientHash == client)
            .ExecuteDeleteAsync(cancelToken);
    }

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
