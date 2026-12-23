using CommonLibraries.AspNetCore.Cors;
using CommonLibraries.AspNetCore.Cors.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries;

public partial class CommonServicesBuilder
{
    /// <summary>Registers the CORS rules.</summary>
    public void AddCors(Action<CorsSettingsBuilder> configure)
    {
        services.AddOptions();
        configure(new CorsSettingsBuilder(services));
    }
}

public partial class CommonInitBuilder
{
    /// <summary>
    /// Adds the CORS headers and answers preflight requests. Goes after <c>UseRouting</c> and before authentication, because
    /// browsers send no credentials with a preflight request.
    /// </summary>
    public void UseCors() => builder.UseMiddleware<CorsMiddleware>();
}
