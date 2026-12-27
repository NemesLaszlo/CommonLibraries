using CommonLibraries.AspNetCore.Filters;
using CommonLibraries.AspNetCore.Services.LifeTimeEvents;
using CommonLibraries.AspNetCore.Services.ViewRender;
using CommonLibraries.AspNetCore.Settings;
using CommonLibraries.Core.Services.Request;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CommonLibraries;

/// <summary>The way into the library: <c>Common()</c> on each of the three objects an application is started with.</summary>
public static class CommonExtensions
{
    /// <summary>Settings of the host: URLs, logging, appsettings.json.</summary>
    public static CommonAppBuilder Common(this WebApplicationBuilder builder) => new(builder);

    /// <summary>Services to register.</summary>
    public static CommonServicesBuilder Common(this IServiceCollection services) => new(services);

    /// <summary>Middleware to add and services to start.</summary>
    public static CommonInitBuilder Common(this IApplicationBuilder builder) => new(builder);
}

/// <summary>First step of the start: configures the host. The methods are next to the features they belong to.</summary>
public partial class CommonAppBuilder
{
    private readonly WebApplicationBuilder builder;

    internal CommonAppBuilder(WebApplicationBuilder builder) => this.builder = builder;
}

/// <summary>Second step of the start: registers services. The methods are next to the features they belong to.</summary>
public partial class CommonServicesBuilder
{
    private readonly IServiceCollection services;

    internal CommonServicesBuilder(IServiceCollection services) => this.services = services;

    /// <summary>Registers accounts and login. The methods are in <c>CommonLibraries.Accounts</c>.</summary>
    public AccountsServicesBuilder Accounts => new(services);

    /// <summary>
    /// Registers the services the other features build on: <see cref="IRequestIdService"/>, <see cref="IViewRenderService"/>
    /// and <see cref="ILifeTimeEvents"/>.
    /// </summary>
    public void AddBaseServices()
    {
        services.AddHttpContextAccessor();
        services.TryAddScoped<IRequestIdService, RequestIdService>();
        services.TryAddTransient<IViewRenderService, ViewRenderService>();
        services.TryAddSingleton<ILifeTimeEvents, LifeTimeEvents>();
        services.AddHostedService<LifetimeEventsHostedService>();
    }

    /// <summary>Adds the filters for JSON responses, error handling and input validation to every controller.</summary>
    public void AddMvcFilters(Action<RequestFilterSettingsBuilder> configure)
    {
        var filters = new RequestFilterSettingsBuilder();
        configure(filters);
        AddMvcFilters(filters.Settings);
    }

    /// <inheritdoc cref="AddMvcFilters(Action{RequestFilterSettingsBuilder})" />
    public void AddMvcFilters(RequestFilterSettings settings)
    {
        services.AddHttpContextAccessor();
        services.TryAddScoped<IRequestIdService, RequestIdService>();
        services.AddSingleton(settings);
        services.Configure<MvcOptions>(options =>
        {
            addExtra(FilterPosition.Start);
            if (settings.SystemFilters.Contains(SystemFilter.ProducesJson))
                options.Filters.Add(new ProducesAttribute("application/json"));
            addExtra(FilterPosition.AfterProducesJson);
            if (settings.SystemFilters.Contains(SystemFilter.ExceptionHandling))
                options.Filters.Add<ExceptionHandlingFilter>();
            addExtra(FilterPosition.AfterExceptionHandling);
            if (settings.SystemFilters.Contains(SystemFilter.InputValidation))
                options.Filters.Add<ValidateModelStateFilter>();
            addExtra(FilterPosition.End);

            void addExtra(FilterPosition position)
            {
                foreach (var (filter, _) in settings.ExtraFilters.Where(e => e.Position == position))
                    if (filter is Type type)
                        options.Filters.Add(type);
                    else
                        options.Filters.Add((IFilterMetadata)filter);
            }
        });
    }
}

/// <summary>Registers accounts and login, with the extension methods of <c>CommonLibraries.Accounts</c>.</summary>
public class AccountsServicesBuilder
{
    internal AccountsServicesBuilder(IServiceCollection services) => Services = services;

    /// <summary>The services of the application, for the extension methods.</summary>
    public IServiceCollection Services { get; }
}

/// <summary>Last step of the start: adds middleware and starts services. The methods are next to the features they belong to.</summary>
public partial class CommonInitBuilder
{
    private readonly IApplicationBuilder builder;

    internal CommonInitBuilder(IApplicationBuilder builder) => this.builder = builder;
}
