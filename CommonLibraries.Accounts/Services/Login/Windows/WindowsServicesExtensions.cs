using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Windows;

/// <summary>Registers the login with a Windows account.</summary>
internal static class WindowsServicesExtensions
{
    public static void AddWindowsLogin(this IServiceCollection services)
    {
        services.AddAuthentication();
        // AddNegotiate would register the scheme here, before the settings are read. These lines do the same later.
        services.AddSingleton<WindowsSchemes>();
        services.AddSingleton<IConfigureOptions<AuthenticationOptions>>(provider => provider.GetRequiredService<WindowsSchemes>());
        services.AddSingleton<IConfigureOptions<NegotiateOptions>>(provider => provider.GetRequiredService<WindowsSchemes>());
        // Leaves the work to IIS when the application runs there.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<NegotiateOptions>, PostConfigureNegotiateOptions>());
        services.AddTransient<WindowsHandler>();
        services.AddSingleton<WindowsFailures>();
        services.AddScoped<IWindowsLoginService, WindowsLoginService>();
    }
}
