using CommonLibraries.AspNetCore.Frontend;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries;

public partial class CommonServicesBuilder
{
    /// <summary>Registers one or more built frontends to serve.</summary>
    public void AddFrontend(Action<FrontendSettings>? configure = null)
    {
        services.Configure(configure ?? (_ => { }));
        services.AddSingleton<FrontendService>();
    }
}

public partial class CommonInitBuilder
{
    /// <summary>
    /// Serves the files of the frontends. The list of files is read once, here. Requests for anything else go on to the next
    /// middleware; for routes inside a frontend, add <see cref="FrontendEndpoints.MapFrontendFallback"/>.
    /// </summary>
    /// <exception cref="DirectoryNotFoundException">The folder of a frontend does not exist.</exception>
    public void UseFrontend()
    {
        var frontend = builder.ApplicationServices.GetRequiredService<FrontendService>();
        frontend.Initialize();
        builder.Use(frontend.ServeAsync);
    }
}

/// <summary>Extension methods for the endpoints of a frontend.</summary>
public static class FrontendEndpoints
{
    /// <summary>
    /// Answers paths that nothing else knows with the page of the frontend, whose own router then shows the right view. Paths
    /// that look like a file stay unknown. Needs <c>UseFrontend</c>.
    /// </summary>
    public static IEndpointConventionBuilder MapFrontendFallback(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapFallback(endpoints.ServiceProvider.GetRequiredService<FrontendService>().ServePageAsync);
}
