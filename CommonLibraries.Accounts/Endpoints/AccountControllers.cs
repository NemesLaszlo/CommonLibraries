using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace CommonLibraries.Accounts.Endpoints;

/// <summary>
/// Finds the controllers of this library. They are internal, which ASP.NET Core's own provider skips: so an application that
/// only references the library has no such endpoints.
/// </summary>
internal sealed class AccountControllers : ControllerFeatureProvider
{
    protected override bool IsController(TypeInfo typeInfo) =>
        typeInfo.Assembly == typeof(AccountControllers).Assembly && typeInfo is { IsClass: true, IsAbstract: false }
        && typeof(ControllerBase).IsAssignableFrom(typeInfo);
}
