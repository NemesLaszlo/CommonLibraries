namespace CommonLibraries.AspNetCore.HostedJobs.Infra;

/// <summary>What a job does at the moment.</summary>
internal enum HostedJobState
{
    /// <summary>The application has not started its jobs yet.</summary>
    NotStarted,

    /// <summary>It is switched off in its settings.</summary>
    Off,

    /// <summary>It waits for its next run.</summary>
    Waiting,

    /// <summary>It runs.</summary>
    Running
}
