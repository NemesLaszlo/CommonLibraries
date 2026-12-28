using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.SignalR;

namespace CommonLibraries.Accounts.Authorization.Handlers;

/// <summary>
/// Refuses users whose profile is not complete, wherever a signed-in user is needed: on endpoints, in MVC filters, on the methods
/// of hubs, and when the application asks <c>IAuthorizationService</c> itself. Only <see cref="AllowIncompleteProfileAttribute"/>
/// lets them in. Without a requirement of its own, this handler takes part in every decision.
/// </summary>
internal sealed class CompleteProfileHandler(SessionStore store, IOwnFields? fields = null) : IAuthorizationHandler
{
    private static readonly object refused = new();

    public async Task HandleAsync(AuthorizationHandlerContext context)
    {
        if (fields == null || SignedInUser.SessionOf(context.User) is not { } session)
            return;
        var request = requestOf(context.Resource);
        if (request?.GetEndpoint()?.Metadata.GetMetadata<AllowIncompleteProfileAttribute>() != null
            || (context.Resource is HubInvocationContext call && call.HubMethod.IsDefined(typeof(AllowIncompleteProfileAttribute), true)))
            return;
        var cancelToken = request?.RequestAborted ?? CancellationToken.None;
        var user = await store.FindAsync(session, isUse: false, cancelToken);
        if (user == null || user.ProfileComplete)
            return;
        user.ProfileComplete = await fields.AreCompleteAsync(user.AccountId, cancelToken);
        if (user.ProfileComplete)
            return;
        if (request != null)
            request.Items[refused] = true;
        context.Fail(new AuthorizationFailureReason(this, "The profile is not complete"));
    }

    /// <summary>True when this is why the request was refused.</summary>
    public static bool Refused(HttpContext context) => context.Items.ContainsKey(refused);

    /// <summary>The request, or null for something else, which the application may ask about. The check runs then too.</summary>
    private static HttpContext? requestOf(object? resource) => resource switch
    {
        HttpContext http => http,
        AuthorizationFilterContext filter => filter.HttpContext,
        HubInvocationContext call => call.Context.GetHttpContext(),
        _ => null
    };
}
