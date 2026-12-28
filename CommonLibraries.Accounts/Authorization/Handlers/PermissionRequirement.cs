using Microsoft.AspNetCore.Authorization;

namespace CommonLibraries.Accounts.Authorization.Handlers;

/// <summary>The policy of a permission asks for it.</summary>
internal sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;

    /// <summary>For the log of ASP.NET Core, which names what was missing.</summary>
    public override string ToString() => $"The permission {Permission}";
}
