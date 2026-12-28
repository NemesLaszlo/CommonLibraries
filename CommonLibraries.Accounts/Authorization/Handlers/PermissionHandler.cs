using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.AspNetCore.Authorization;

namespace CommonLibraries.Accounts.Authorization.Handlers;

/// <summary>Lets in who holds the permission. The session has all permissions of the user, the included ones too, so one look is enough.</summary>
internal sealed class PermissionHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (SignedInUser.PermissionsOf(context.User).Contains(requirement.Permission))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
