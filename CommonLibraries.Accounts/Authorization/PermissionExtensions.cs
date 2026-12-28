using System.Security.Claims;
using CommonLibraries.Accounts.Services.Sessions;

namespace CommonLibraries;

/// <summary>Asks about the permissions of the signed-in user.</summary>
public static class PermissionExtensions
{
    /// <summary>
    /// True when the user holds the permission, directly or through another one. For code that does more for some users; an endpoint
    /// that needs a permission has <c>[Authorize(nameof(Permission.AuditReader))]</c> instead. False when nobody is signed in.
    /// </summary>
    /// <typeparam name="TPermission">The enum that was given to <c>AddAccounts</c>.</typeparam>
    /// <param name="user">The user of the request, or of a call to a hub.</param>
    /// <param name="permission">The permission.</param>
    public static bool HasPermission<TPermission>(this ClaimsPrincipal user, TPermission permission) where TPermission : struct, Enum =>
        SignedInUser.PermissionsOf(user).Contains(permission.ToString());
}
