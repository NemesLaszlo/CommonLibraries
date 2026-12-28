using CommonLibraries.Administration.Controllers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.Authorization;

/// <summary>Pages of the administration that only the tests have, one for each permission.</summary>
internal sealed class TestPages : IApplicationFeatureProvider<ControllerFeature>
{
    public static void Add(WebApplicationBuilder builder) =>
        builder.Services.AddControllers().ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new TestPages()));

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        foreach (var type in typeof(TestPages).Assembly.DefinedTypes.Where(t => t.IsSubclassOf(typeof(AdministrationController))))
            feature.Controllers.Add(type);
    }
}
