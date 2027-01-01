namespace CommonLibraries.AspNetCore.HostedJobs.Infra;

/// <summary>How a job is doing on this server.</summary>
/// <param name="Name">Its name.</param>
/// <param name="State">What it does at the moment.</param>
/// <param name="LastRun">Its last run since the start of the application, or null when there was none.</param>
/// <param name="NextRun">When it is due again (UTC), or null when it is not.</param>
internal sealed record HostedJobStatus(string Name, HostedJobState State, HostedJobRun? LastRun, DateTime? NextRun);
