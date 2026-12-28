using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>Registers the logins with Microsoft, Google and Okta.</summary>
internal static class ProviderServicesExtensions
{
    public static void AddProviderLogins(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddAuthentication();
        services.AddSingleton<LoginProviders>();
        // AddOpenIdConnect would need to know the providers here, before the settings are read. These lines do the same later.
        services.AddSingleton<ProviderSchemes>();
        services.AddSingleton<IConfigureOptions<AuthenticationOptions>>(provider => provider.GetRequiredService<ProviderSchemes>());
        services.AddSingleton<IConfigureOptions<OpenIdConnectOptions>>(provider => provider.GetRequiredService<ProviderSchemes>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<OpenIdConnectOptions>, OpenIdConnectPostConfigureOptions>());
        services.AddTransient<ProviderHandler>();
        services.AddSingleton<ProviderEvents>();
        services.AddSingleton<ProviderFailures>();
        services.AddSingleton<ReturnAddresses>();
        services.AddSingleton<IProviderLoginService, ProviderLoginService>();
        services.AddScoped<IProviderAccountService, ProviderAccountService>();
        services.AddScoped<ILinkedLoginService, LinkedLoginService>();
    }
}
