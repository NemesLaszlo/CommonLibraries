using CommonLibraries.Administration.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace CommonLibraries.Administration.Services;

/// <summary>
/// Adds the controllers of this library. They are internal, so ASP.NET Core does not find them itself: an application that only
/// references the library has no such endpoints.
/// </summary>
internal sealed class AdministrationControllers : IApplicationFeatureProvider<ControllerFeature>
{
    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        foreach (var type in typeof(AdministrationController).Assembly.DefinedTypes)
            if (!type.IsAbstract && typeof(ControllerBase).IsAssignableFrom(type))
                feature.Controllers.Add(type);
    }
}
