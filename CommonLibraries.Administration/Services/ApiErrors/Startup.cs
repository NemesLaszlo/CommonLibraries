using CommonLibraries.Administration.Filters;
using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Administration.Settings;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Administration.Services.ApiErrors;

/// <summary>Registers the API errors.</summary>
internal static class ApiErrorsStartupExtensions
{
    public static void AddApiErrors(this IServiceCollection services, SettingFields fields)
    {
        fields.Add<ApiErrorSettings>(ApiErrorSettings.Section, s => s.KeepFor);
        services.AddSingleton<ApiErrorQueue>();
        services.AddSingleton<ApiErrorRecorder>();
        services.AddHostedService<ApiErrorWriter>();
        services.AddScoped<IApiErrorQueryService, ApiErrorQueryService>();
        services.AddScoped<IStatusSource, ApiErrorStatus>();
        // Around all other filters, so it sees what they made of an exception.
        services.Configure<MvcOptions>(options => options.Filters.Add<ApiErrorFilter>(int.MinValue));
        // The first one, because a handler of the application that answers keeps the others from seeing the error.
        services.Insert(0, ServiceDescriptor.Singleton<IExceptionHandler, ApiErrorHandler>());
    }
}
