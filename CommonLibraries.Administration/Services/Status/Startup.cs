using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Administration.Services.Status;

/// <summary>Registers the status page.</summary>
internal static class StatusStartup
{
    /// <summary>The sources of the library come first, and so do their lines on the page.</summary>
    public static void AddStatus(this IServiceCollection services)
    {
    }
}
