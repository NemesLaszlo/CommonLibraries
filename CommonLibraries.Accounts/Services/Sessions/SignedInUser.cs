using System.Security.Claims;

namespace CommonLibraries.Accounts.Services.Sessions;

/// <summary>What the database says about a session that has not ended. The permissions are all that the user has, the included ones too.</summary>
internal sealed record SignedInUser(Guid SessionId, Guid AccountId, string UserName, string[] Permissions, DateTime Created, DateTime LastSeen,
    DateTime Ends)
{
    /// <summary>The scheme of the session cookie. It is part of what protects the cookie: another name signs everybody out.</summary>
    public const string Scheme = "Accounts";

    private const string SessionClaim = "account-session";
    private const string PermissionClaim = "account-permission";

    /// <summary>Remembered once it is true, because a complete profile stays complete.</summary>
    public bool ProfileComplete { get; set; }

    /// <summary>The user as the application sees it. A new one each time, because the application may add claims.</summary>
    public ClaimsPrincipal ToPrincipal() => principalOf(
    [
        claim(ClaimTypes.NameIdentifier, AccountId.ToString()),
        claim(ClaimTypes.Name, UserName),
        claim(SessionClaim, SessionId.ToString()),
        .. Permissions.Select(permission => claim(PermissionClaim, permission))
    ]);

    /// <summary>A user without a session yet, for the sign-in.</summary>
    public static ClaimsPrincipal PrincipalOf(Guid accountId) => principalOf([claim(ClaimTypes.NameIdentifier, accountId.ToString())]);

    /// <summary>The session of a user, or null when the user did not come from the session cookie.</summary>
    public static Guid? SessionOf(ClaimsPrincipal? user) => idOf(user, SessionClaim);

    /// <summary>The account of a user, or null when the user did not come from the session cookie.</summary>
    public static Guid? AccountOf(ClaimsPrincipal? user) => idOf(user, ClaimTypes.NameIdentifier);

    /// <summary>All permissions of a user. Claims that somebody else added, such as the application or a provider, do not count.</summary>
    public static string[] PermissionsOf(ClaimsPrincipal? user) =>
        [.. user?.FindAll(c => c.Type == PermissionClaim && c.Issuer == Scheme).Select(c => c.Value) ?? []];

    private static Guid? idOf(ClaimsPrincipal? user, string type) =>
        Guid.TryParse(user?.FindFirst(c => c.Type == type && c.Issuer == Scheme)?.Value, out var id) ? id : null;

    private static ClaimsPrincipal principalOf(IEnumerable<Claim> claims) => new(new ClaimsIdentity(claims, Scheme));

    private static Claim claim(string type, string value) => new(type, value, ClaimValueTypes.String, Scheme);
}
