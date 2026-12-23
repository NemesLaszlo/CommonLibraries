namespace CommonLibraries.AspNetCore.Services.LifeTimeEvents;

/// <summary>What to run when the application starts and stops. Set the actions before <c>app.Run()</c>.</summary>
public interface ILifeTimeEvents
{
    /// <summary>Runs once the application accepts requests.</summary>
    Action<IServiceProvider>? OnStarted { get; set; }

    /// <summary>Runs when the stop begins, while requests are still being finished.</summary>
    Action<IServiceProvider>? OnStopping { get; set; }

    /// <summary>Runs after the last request.</summary>
    Action<IServiceProvider>? OnStopped { get; set; }
}

internal sealed class LifeTimeEvents : ILifeTimeEvents
{
    public Action<IServiceProvider>? OnStarted { get; set; }

    public Action<IServiceProvider>? OnStopping { get; set; }

    public Action<IServiceProvider>? OnStopped { get; set; }
}
