using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace CommonLibraries.Administration.Services.Status;

/// <summary>Counts in front of all other steps of the pipeline, so files and refused requests are among them.</summary>
internal sealed class RequestCounterFilter(RequestCounter counter) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, nextStep) =>
        {
            counter.Add();
            return nextStep(context);
        });
        next(app);
    };
}
