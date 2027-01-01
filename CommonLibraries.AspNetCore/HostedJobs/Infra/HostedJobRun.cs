namespace CommonLibraries.AspNetCore.HostedJobs.Infra;

/// <summary>A run of a job that is over.</summary>
/// <param name="EndedAt">When it ended (UTC).</param>
/// <param name="Succeeded">False when it threw an exception.</param>
internal sealed record HostedJobRun(DateTime EndedAt, bool Succeeded);
