using System.Text.Json;
using CommonLibraries.Core.ErrorHandling.DTOs;

namespace CommonLibraries.AspNetCore.LongPollingJobs;

/// <summary>The state of a job for the caller.</summary>
/// <typeparam name="TError">The application's error codes.</typeparam>
/// <typeparam name="TContext">The input of the job.</typeparam>
/// <typeparam name="TProgress">What the job reports while it works.</typeparam>
/// <typeparam name="TResult">What the job returns.</typeparam>
public class LongPollingJobInfoDTO<TError, TContext, TProgress, TResult> where TError : struct, Enum
{
    /// <summary>The id to poll with.</summary>
    public Guid Id { get; init; }

    /// <summary>The name of the job.</summary>
    public string? JobName { get; init; }

    /// <summary>Where the job is.</summary>
    public LongPollingJobStatus Status { get; init; }

    /// <summary>The server that runs the job.</summary>
    public string? InstanceId { get; init; }

    /// <summary>When the job was started (UTC).</summary>
    public DateTime Started { get; init; }

    /// <summary>When the job ended (UTC).</summary>
    public DateTime? Ended { get; init; }

    /// <summary>The input of the job.</summary>
    public TContext? Context { get; init; }

    /// <summary>The last progress the job reported.</summary>
    public TProgress? Progress { get; init; }

    /// <summary>The result; set when the status is <see cref="LongPollingJobStatus.Success"/>.</summary>
    public TResult? Result { get; init; }

    /// <summary>The error; set when the status is <see cref="LongPollingJobStatus.Error"/>.</summary>
    public ErrorResponseDTO<TError>? Error { get; init; }

    internal static LongPollingJobInfoDTO<TError, TContext, TProgress, TResult> Build(LongPollingJobInfo job, JsonSerializerOptions options)
    {
        return new LongPollingJobInfoDTO<TError, TContext, TProgress, TResult>
        {
            Id = job.Id,
            JobName = job.JobName,
            Status = job.Status,
            InstanceId = job.InstanceId,
            // Some databases do not store that a time is in UTC, and a browser would read it as a local one.
            Started = DateTime.SpecifyKind(job.Started, DateTimeKind.Utc),
            Ended = job.Ended is { } ended ? DateTime.SpecifyKind(ended, DateTimeKind.Utc) : null,
            Context = read<TContext>(job.ContextJson),
            Progress = read<TProgress>(job.ProgressJson),
            Result = job.Status == LongPollingJobStatus.Success ? read<TResult>(job.ContentJson) : default,
            Error = job.Status == LongPollingJobStatus.Error ? read<ErrorResponseDTO<TError>>(job.ContentJson) : null
        };

        T? read<T>(string? json) => string.IsNullOrEmpty(json) ? default : json.FromJson<T>(options);
    }
}
