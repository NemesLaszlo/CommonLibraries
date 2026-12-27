using CommonLibraries.Accounts.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Requests;

/// <summary>
/// Refuses users whose profile is not complete, on every endpoint that needs a signed-in user and has no
/// <see cref="AllowIncompleteProfileAttribute"/>. Without a requirement of its own, it takes part in every decision.
/// </summary>
internal sealed class ProfileCheck(SessionStore store, IOwnFields? fields = null) : IAuthorizationHandler
{
    private static readonly object refused = new();

    public async Task HandleAsync(AuthorizationHandlerContext context)
    {
        if (fields == null || context.Resource is not HttpContext http || SignedInUser.SessionOf(context.User) is not { } session
            || http.GetEndpoint()?.Metadata.GetMetadata<AllowIncompleteProfileAttribute>() != null)
            return;
        var user = await store.FindAsync(session, isUse: false, http.RequestAborted);
        if (user == null || user.ProfileComplete)
            return;
        user.ProfileComplete = await fields.AreCompleteAsync(user.AccountId, http.RequestAborted);
        if (user.ProfileComplete)
            return;
        http.Items[refused] = true;
        context.Fail(new AuthorizationFailureReason(this, "The profile is not complete"));
    }

    /// <summary>True when this is why the request was refused.</summary>
    public static bool Refused(HttpContext context) => context.Items.ContainsKey(refused);
}

/// <summary>The application's own fields, for code that does not know their type. Not registered when there are none.</summary>
internal interface IOwnFields
{
    Task<bool> AreCompleteAsync(Guid accountId, CancellationToken cancelToken);
}

internal sealed class OwnFields<TFields>(IAccountProfile<TFields> profile) : IOwnFields where TFields : class
{
    public Task<bool> AreCompleteAsync(Guid accountId, CancellationToken cancelToken) => profile.IsCompleteAsync(accountId, cancelToken);
}
