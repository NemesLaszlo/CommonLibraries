using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.AspNetCore.HostedJobs.Runs;

/// <summary>The table with the last run of each scheduled job. A context that implements it needs a migration for the table.</summary>
public interface IJobRunDbContext : IDbContext
{
    /// <summary>One row for each job.</summary>
    DbSet<JobRun> JobRuns { get; }
}
