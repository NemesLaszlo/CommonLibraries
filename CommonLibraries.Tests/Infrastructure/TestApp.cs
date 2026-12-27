using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>Error codes of the application under test.</summary>
public enum TestError
{
    General,
    InvalidInput,
    NotFound
}

/// <summary>Starts an application in memory.</summary>
internal static class TestApp
{
    public static async Task<WebApplication> StartAsync(Action<WebApplicationBuilder> configure, Action<WebApplication> use,
        WebApplicationOptions? options = null, TestLog? log = null, Func<WebApplication, Task>? prepare = null)
    {
        var builder = WebApplication.CreateBuilder(options ?? new WebApplicationOptions());
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        if (log != null)
            builder.Logging.SetMinimumLevel(LogLevel.Debug).AddProvider(log);
        configure(builder);
        var app = builder.Build();
        use(app);
        if (prepare != null)
            await prepare(app);
        await app.StartAsync();
        return app;
    }

    /// <summary>The controllers of this assembly, with the filters of the library.</summary>
    public static void AddTestControllers(this WebApplicationBuilder builder)
    {
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(TestApp).Assembly)
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.Configure<Microsoft.AspNetCore.Mvc.ApiBehaviorOptions>(o => o.SuppressModelStateInvalidFilter = true);
        builder.Services.Common().AddBaseServices();
        builder.Services.Common().AddMvcFilters(filters => filters
            .SetUnhandledExceptionHandler(_ => new AppException<TestError>(TestError.General, "Something went wrong"))
            .SetInvalidInputHandler((_, state) => new AppException<TestError>(TestError.InvalidInput, state.Keys.ToArray(), "Invalid input", 400)));
    }
}
