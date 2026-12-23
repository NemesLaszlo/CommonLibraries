using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonLibraries.AspNetCore.LongPollingJobs;

/// <summary>
/// Base class of a job that takes longer than a request should. It gets its dependencies through the constructor, from a scope
/// of its own that lives as long as the job.
/// </summary>
/// <inheritdoc cref="LongPollingJobInfoDTO{TError,TContext,TProgress,TResult}" path="/typeparam" />
public abstract class Job<TError, TContext, TProgress, TResult> where TError : struct, Enum
{
    private Func<TProgress, Task> _reportProgress = _ => Task.CompletedTask;

    /// <summary>The name of the job; the name of the class by default.</summary>
    public virtual string? Name => GetType().Name;

    /// <summary>The id of the job.</summary>
    public Guid Id { get; private set; }

    /// <summary>The log of the job.</summary>
    protected ILogger Log { get; private set; } = NullLogger.Instance;

    /// <summary>Does the work. An <see cref="AppException"/> reaches the caller as it is.</summary>
    /// <param name="context">The input.</param>
    /// <param name="cancelToken">Cancelled on a timeout, or when someone cancels the job.</param>
    protected abstract Task<TResult> Work(TContext context, CancellationToken cancelToken);

    /// <summary>Stores the progress for the caller. Await it before the next one.</summary>
    protected Task ReportProgress(TProgress progress) => _reportProgress(progress);

    internal async Task<string?> RunAsync(Guid id, TContext context, Func<string?, Task> storeProgress, JsonSerializerOptions options,
        ILogger log, CancellationToken cancelToken)
    {
        Id = id;
        Log = log;
        _reportProgress = progress => storeProgress(progress?.ToJson(options));
        return (await Work(context, cancelToken))?.ToJson(options);
    }
}

/// <summary>A job made of a function.</summary>
internal sealed class LambdaJob<TError, TContext, TResult>(IServiceProvider services) : Job<TError, TContext, string, TResult>
    where TError : struct, Enum
{
    private string? _name;
    private Func<TContext, IServiceProvider, CancellationToken, Func<string, Task>, ILogger, Task<TResult>> _work = null!;

    public override string? Name => _name;

    public void Set(string? name, Func<TContext, IServiceProvider, CancellationToken, Func<string, Task>, ILogger, Task<TResult>> work)
    {
        _name = name;
        _work = work;
    }

    protected override Task<TResult> Work(TContext context, CancellationToken cancelToken) =>
        _work(context, services, cancelToken, ReportProgress, Log);
}
