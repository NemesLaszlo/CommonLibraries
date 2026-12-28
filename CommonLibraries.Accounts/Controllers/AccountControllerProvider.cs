using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>
/// Adds the controllers of this library. They are internal, so ASP.NET Core does not find them itself: an application that only
/// references the library has no such endpoints. Those with own fields of the application get their type here.
/// </summary>
internal sealed class AccountControllerProvider(AccountsBuilder accounts) : IApplicationFeatureProvider<ControllerFeature>
{
    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        foreach (var type in typeof(AccountControllerProvider).Assembly.DefinedTypes.Where(t => !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t)))
            feature.Controllers.Add(type.IsGenericTypeDefinition ? type.MakeGenericType(accounts.FieldsType).GetTypeInfo() : type);
    }
}
