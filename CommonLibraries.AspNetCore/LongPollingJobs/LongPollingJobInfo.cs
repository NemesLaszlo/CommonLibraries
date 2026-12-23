using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.AspNetCore.LongPollingJobs;

/// <summary>Implemented by the application's context, so jobs are stored in its database.</summary>
public interface ILongPollingJobsDbContext : IDbContext
{
    /// <summary>The jobs. Old rows are the application's to delete.</summary>
    DbSet<LongPollingJobInfo> LongPollingJobs { get; }
}

/// <summary>The stored state of a job.</summary>
public class LongPollingJobInfo : DbModel<LongPollingJobInfo>, IDomainClass
{
    /// <summary>The id the caller polls with.</summary>
    [Key]
    public Guid Id { get; set; }

    /// <summary>The name of the job.</summary>
    [MaxLength(200)]
    public string? JobName { get; set; }

    /// <summary>Where the job is.</summary>
    [Required]
    public LongPollingJobStatus Status { get; set; }

    /// <summary>The server that runs the job, from <see cref="LongPollingJobsSettings.InstanceId"/>.</summary>
    [MaxLength(100)]
    public string? InstanceId { get; set; }

    /// <summary>The input of the job.</summary>
    public string? ContextJson { get; set; }

    /// <summary>When the job was started (UTC).</summary>
    [Required]
    public DateTime Started { get; set; }

    /// <summary>When the job ended (UTC).</summary>
    public DateTime? Ended { get; set; }

    /// <summary>The last progress the job reported.</summary>
    public string? ProgressJson { get; set; }

    /// <summary>The result, or the error.</summary>
    public string? ContentJson { get; set; }
}

/// <summary>The states of a job.</summary>
public enum LongPollingJobStatus
{
    /// <summary>The job works.</summary>
    Running,

    /// <summary>The job is done and has a result.</summary>
    Success,

    /// <summary>The job failed and has an error.</summary>
    Error,

    /// <summary>Someone cancelled the job.</summary>
    Canceled,

    /// <summary>The job took too long.</summary>
    TimedOut
}
