using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.AspNetCore.Cors.Settings;

/// <summary>Sets up CORS: rules for every endpoint, and handlers for those with an attribute.</summary>
public class CorsSettingsBuilder
{
    private readonly IServiceCollection _services;

    internal CorsSettingsBuilder(IServiceCollection services) => _services = services;

    /// <summary>Reads the rules from the section <c>HttpSettings:Cors</c>.</summary>
    public void SetDefault(IConfiguration configuration) => _services.Configure<CorsHeaders>(configuration.GetSection("HttpSettings:Cors"));

    /// <summary>Sets the rules in code.</summary>
    public void SetDefault(Action<CorsHeaders> configure) => _services.Configure(configure);

    /// <summary>Adds a handler for the endpoints that carry <typeparamref name="TAttribute"/>.</summary>
    public void AddCustomHandler<THandler, TAttribute>() where TAttribute : Attribute where THandler : CorsHandler<TAttribute> =>
        _services.AddTransient<ICorsHandler, THandler>();
}
