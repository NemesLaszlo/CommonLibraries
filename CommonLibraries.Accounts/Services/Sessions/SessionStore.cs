using System.Buffers.Text;
using System.Linq.Expressions;
using System.Security.Cryptography;
using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Models.Sessions;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Sessions;

/// <summary>
/// Keeps the sessions in the database, for the cookie handler of ASP.NET Core. The cookie has a random secret, the database only
/// its hash. What was read counts for <see cref="LoginSettings.SessionCheckInterval"/>, except the permissions: every request reads them
/// again, so a change counts at the next one.
/// </summary>
internal sealed class SessionStore(IServiceScopeFactory scopes, DirectoryRecheck directory, IOptions<LoginSettings> settings, HeldPermissions held,
    TimeProvider clock)
    : ITicketStore, IDisposable
{
    private static readonly object newSession = new();

    // By the hash of the secret for requests, and by the id of the session for open connections.
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    // What a request has read before something was forgotten can be old, so it is not remembered after that.
    private readonly Lock _remembering = new();
    private int _timesForgotten;

    // How exact LastSeen is. Otherwise every request would write. Short sessions need it more exact, or they would end in use.
    private readonly TimeSpan _lastSeenStep = TimeSpan.FromTicks(Math.Min(TimeSpan.FromMinutes(5).Ticks, settings.Value.SessionDuration.Ticks / 4));

    /// <summary>
    /// Lets the next sign-in of this request make a session of its own. The cookie handler would otherwise put the new user into
    /// the session that the browser already has, whose secret may be known to somebody else.
    /// </summary>
    public static void IgnoreCookieOf(HttpContext context) => context.Items[newSession] = true;

    /// <summary>Uses the context of the request, so a sign-in can be part of a transaction.</summary>
    public async Task<string> StoreAsync(AuthenticationTicket ticket, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var secret = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var now = clock.GetUtcNow().UtcDateTime;
        var db = httpContext.RequestServices.GetRequiredService<IAccountsDbContext>();
        var slides = ticket.Properties.AllowRefresh == true;
        db.AccountSessions.Add(new AccountSession
        {
            Id = Guid.NewGuid(),
            SecretHash = Sha256Hex.Of(secret),
            AccountId = SignedInUser.AccountOf(ticket.Principal) ?? throw new InvalidOperationException("Only accounts of the library can have a session."),
            Device = DeviceName.Of(httpContext.Request.Headers.UserAgent),
            Created = now,
            LastSeen = now,
            Ends = slides ? now + settings.Value.SessionDuration : ticket.Properties.ExpiresUtc!.Value.UtcDateTime,
            Slides = slides
        });
        await db.SaveChangesAsync(cancellationToken);
        return secret;
    }

    public async Task<AuthenticationTicket?> RetrieveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken)
    {
        if (httpContext.Items.ContainsKey(newSession))
            return null;
        var hash = Sha256Hex.Of(key);
        // An open connection is no use, but long polling keeps sending requests for it. The calls to the hub count instead.
        var isUse = httpContext.GetEndpoint()?.Metadata.GetMetadata<HubMetadata>() == null;
        var user = await findAsync(hash, s => s.SecretHash == hash, isUse, readPermissions: isUse, cancellationToken);
        return user == null ? null : new AuthenticationTicket(user.ToPrincipal(), new AuthenticationProperties
        {
            IssuedUtc = user.Created,
            ExpiresUtc = user.Ends
        }, SignedInUser.Scheme);
    }

    /// <summary>The session, or null when it has ended. Use moves the end of a session.</summary>
    public Task<SignedInUser?> FindAsync(Guid sessionId, bool isUse, CancellationToken cancelToken) =>
        findAsync(sessionId, s => s.Id == sessionId, isUse, readPermissions: false, cancelToken);

    /// <summary>Those of the sessions that have not ended, straight from the database. This is not a use of them.</summary>
    public async Task<IReadOnlyList<SignedInUser>> ReadAsync(IEnumerable<Guid> sessionIds, CancellationToken cancelToken)
    {
        var found = new List<SignedInUser>();
        // The databases limit how many values a query can have.
        foreach (var ids in sessionIds.Distinct().Chunk(500))
            found.AddRange(await readAsync(s => ids.Contains(s.Id), false, cancelToken));
        return found;
    }

    /// <summary>Makes this server look again. The others notice within <see cref="LoginSettings.SessionCheckInterval"/>.</summary>
    public void Forget(Func<SignedInUser, bool> which)
    {
        lock (_remembering)
        {
            _timesForgotten++;
            foreach (var key in _cache.Keys)
                if (_cache.TryGetValue(key, out SignedInUser? user) && which(user!))
                    _cache.Remove(key);
        }
    }

    // Not cancelled with the request: whoever signs out and closes the page is signed out.
    public async Task RemoveAsync(string key)
    {
        var hash = Sha256Hex.Of(key);
        await using var scope = scopes.CreateAsyncScope();
        var now = clock.GetUtcNow().UtcDateTime;
        await scope.ServiceProvider.GetRequiredService<IAccountsDbContext>().AccountSessions
            .Where(s => s.SecretHash == hash && s.Revoked == null).ExecuteUpdateAsync(set => set.SetProperty(s => s.Revoked, now));
        _cache.TryGetValue(hash, out SignedInUser? user);
        // Also when it is not remembered: another request may have read it before the sign-out, and would remember it now.
        Forget(u => u.SessionId == user?.SessionId);
    }

    public void Dispose() => _cache.Dispose();

    // The cookie handler calls the methods that know the request. These could only do half of it.
    Task<string> ITicketStore.StoreAsync(AuthenticationTicket ticket) => throw needsRequest();

    Task<AuthenticationTicket?> ITicketStore.RetrieveAsync(string key) => throw needsRequest();

    Task ITicketStore.RenewAsync(string key, AuthenticationTicket ticket) =>
        throw new NotSupportedException("A session is not given to another user. Sign in with the methods of the library.");

    private static NotSupportedException needsRequest() => new("A session needs a request.");

    private async Task<SignedInUser?> findAsync(object key, Expression<Func<AccountSession, bool>> which, bool isUse, bool readPermissions,
        CancellationToken cancelToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var timesForgotten = Volatile.Read(ref _timesForgotten);
        if (_cache.TryGetValue(key, out SignedInUser? cached) && cached!.Ends > now && !(isUse && cached.LastSeen < now - _lastSeenStep)
            && !(readPermissions && await hasOtherPermissionsAsync(cached, cancelToken)))
            return cached;
        var user = (await readAsync(which, isUse, cancelToken)).SingleOrDefault();
        if (user == null)
        {
            // What was read before counts no more, also not for a request that is no use of the session.
            if (cached != null)
                Forget(u => u.SessionId == cached.SessionId);
            return null;
        }
        lock (_remembering)
            if (timesForgotten == _timesForgotten)
            {
                _cache.Set(key, user, settings.Value.SessionCheckInterval);
                _cache.Set(user.SessionId, user, settings.Value.SessionCheckInterval);
            }
        return user;
    }

    private async Task<bool> hasOtherPermissionsAsync(SignedInUser user, CancellationToken cancelToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<IAccountsDbContext>().AccountPermissions
            .Where(p => p.AccountId == user.AccountId).Select(p => p.Permission).ToArrayAsync(cancelToken);
        return !held.Of(stored).SequenceEqual(user.Permissions);
    }

    // Every check of a session comes through here: that of a request, of a call to a hub, and of the open connections.
    private async Task<IReadOnlyList<SignedInUser>> readAsync(Expression<Func<AccountSession, bool>> which, bool isUse, CancellationToken cancelToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IAccountsDbContext>();
        var now = clock.GetUtcNow().UtcDateTime;
        var sessions = await db.AccountSessions.Where(which).Where(s => s.Revoked == null && s.Ends > now)
            .Join(db.Accounts.Where(a => !a.Disabled), s => s.AccountId, a => a.Id,
                (s, a) => new { s.Id, s.AccountId, a.UserName, a.Source, a.LastDirectoryCheck, s.Created, s.LastSeen, s.Ends, s.Slides })
            .ToArrayAsync(cancelToken);
        // Before the permissions are read, because the directory can change them.
        var gone = await directory.FindGoneAsync(sessions.Select(s => (s.AccountId, s.Source, s.LastDirectoryCheck)), cancelToken);
        sessions = [.. sessions.Where(s => !gone.Contains(s.AccountId))];
        if (sessions.Length == 0)
            return [];

        var accounts = sessions.Select(s => s.AccountId).Distinct().ToArray();
        var permissions = (await db.AccountPermissions.Where(p => accounts.Contains(p.AccountId)).Select(p => new { p.AccountId, p.Permission })
            .ToArrayAsync(cancelToken)).ToLookup(p => p.AccountId, p => p.Permission);
        var users = new List<SignedInUser>();
        foreach (var s in sessions)
        {
            var user = new SignedInUser(s.Id, s.AccountId, s.UserName, held.Of(permissions[s.AccountId]), s.Created, s.LastSeen, s.Ends);
            users.Add(isUse && user.LastSeen < now - _lastSeenStep ? await extendAsync(db, user, s.Slides, now, cancelToken) : user);
        }
        return users;
    }

    /// <summary>Writes that the session is in use, which moves the end of one that slides.</summary>
    private async Task<SignedInUser> extendAsync(IAccountsDbContext db, SignedInUser user, bool slides, DateTime now, CancellationToken cancelToken)
    {
        var used = user with { LastSeen = now, Ends = slides ? now + settings.Value.SessionDuration : user.Ends };
        await db.AccountSessions.Where(s => s.Id == user.SessionId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.LastSeen, used.LastSeen).SetProperty(s => s.Ends, used.Ends), cancelToken);
        return used;
    }
}
