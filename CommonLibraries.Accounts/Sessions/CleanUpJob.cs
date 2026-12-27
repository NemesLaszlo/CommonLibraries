using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.AspNetCore.HostedJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Sessions;

/// <summary>Deletes what has ended. It goes by time alone, so all servers may do it at once.</summary>
internal sealed class CleanUpJob(IOptionsMonitor<CleanUpSettings> cleanUp, IOptions<LoginSettings> login, TimeProvider clock)
    : IHostedJob<CleanUpSettings>
{
    public string Name => "Accounts clean-up";

    public IOptionsMonitor<CleanUpSettings> GetSettings() => cleanUp;

    public async Task Run(CleanUpSettings settings, IServiceProvider services, CancellationToken cancelToken)
    {
        var db = services.GetRequiredService<IAccountsDbContext>();
        var now = clock.GetUtcNow().UtcDateTime;
        await db.AccountSessions.Where(s => s.Ends < now || s.Revoked != null).ExecuteDeleteAsync(cancelToken);
        await db.AccountTokens.Where(t => t.Ends < now || t.Used != null).ExecuteDeleteAsync(cancelToken);
        var counted = now - login.Value.Limits.Window;
        await db.AccountAttempts.Where(a => a.At < counted).ExecuteDeleteAsync(cancelToken);
    }
}
