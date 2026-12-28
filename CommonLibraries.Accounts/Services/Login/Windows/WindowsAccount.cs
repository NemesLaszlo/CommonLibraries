using System.Security.Claims;

namespace CommonLibraries.Accounts.Services.Login.Windows;

/// <summary>The Windows account that a browser has proved to have.</summary>
/// <param name="Name"><c>CORP\ada</c> on Windows, and <c>ada@CORP.EXAMPLE.COM</c> elsewhere.</param>
/// <param name="Sid">The security identifier, which no other account ever has. Only Windows tells it.</param>
internal sealed record WindowsAccount(string Name, string? Sid)
{
    /// <summary>The account, or null when it does not say for sure who it is.</summary>
    public static WindowsAccount? Of(ClaimsPrincipal principal)
    {
        if (principal.Identity is not { IsAuthenticated: true, Name: { Length: > 0 } name } identity)
            return null;
        if (principal.FindFirst(ClaimTypes.PrimarySid)?.Value is { Length: > 0 } sid)
            return new WindowsAccount(name, sid);
        // Without the identifier, only the names of Kerberos say from which domain they are.
        return identity.AuthenticationType == "Kerberos" ? new WindowsAccount(name, null) : null;
    }
}
