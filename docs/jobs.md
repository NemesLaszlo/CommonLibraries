# Jobs

## On a schedule

```csharp
using CommonLibraries.AspNetCore.HostedJobs;

public class CleanupSettings : HostedJobSettings
{
    public TimeSpan KeepFor { get; set; }
}

public class CleanupJob(IOptionsMonitor<CleanupSettings> settings) : IHostedJob<CleanupSettings>
{
    public string Name => "Cleanup";

    public IOptionsMonitor<CleanupSettings> GetSettings() => settings;

    public async Task Run(CleanupSettings settings, IServiceProvider services, CancellationToken cancelToken)
    {
        var db = services.GetRequiredService<StoreDbContext>(); // new for every run
        // ...
    }
}
```

```csharp
builder.Services.Configure<CleanupSettings>(builder.Configuration.GetSection("Jobs:Cleanup"));
builder.Services.Common().AddHostedJob<CleanupJob, CleanupSettings>();
// after the migration, when the jobs may start:
app.Common().InitializeHostedJobs();
```

```json
"Jobs": {
  "Cleanup": {
    "Enabled": true,
    "KeepFor": "30.00:00:00",
    "IntervalSettings": { "FirstRunAt": "03:00:00", "Interval": "1.00:00:00", "DayFilter": [ "Saturday", "Sunday" ] }
  }
}
```

| Setting | Meaning |
|---|---|
| `FirstRunAt` | The time of day of the first run, in the time zone of the server. Without it the job runs at the start |
| `Interval` | The time between two runs; a day by default. With `FirstRunAt` and less than a day, the runs start again at `FirstRunAt` every day |
| `DayFilter`, `DateFilter`, `MonthFilter` | Runs only on these days of the week, days of the month, or months |

- For a weekly job, use an interval of one day and a `DayFilter`. An interval of several days counts from the start of the
  application, so together with a filter it may never meet the right day.
- A change of the settings takes effect at once, without a restart.
- A job never runs twice at the same time on one server. A run that is due while the last one still works is skipped.
- A run that fails is logged, and the schedule goes on. Runs missed while the application was down are not made up for.
- A daily job runs once on the days when the clock changes.
- **Every server runs its own schedule.** With several servers, let [one of them do the work](#one-server-for-each-run), or make the
  job safe to run on all.

## One server for each run

Let your context implement `IJobRunDbContext`, add a migration for its table, and register it:

```csharp
builder.Services.Common().AddJobRuns<StoreDbContext>();
```

The job then asks before it works:

```csharp
using CommonLibraries.AspNetCore.HostedJobs.Runs;

public async Task Run(CleanupSettings settings, IServiceProvider services, CancellationToken cancelToken)
{
    if (!await jobRuns.TryClaimAsync(Name, settings, cancelToken)) // an IJobRunService from the constructor
        return;
    // ...
}
```

- The first server takes the run, and the others skip it. They get true again when nine tenths of the interval are over.
- The interval must be the same on every server. With `FirstRunAt` it has to divide a day evenly:
  `settings.ReadJob<CleanupSettings>("Jobs:Cleanup")` [finds such a mistake](settings.md#find-every-mistake-at-once) at the start.
- When the work fails or its server dies, no other server takes it over. The next run has to find what is left.
- A server that starts more often than the interval does not repeat a job without `FirstRunAt`.

## Longer than a request

A browser should not wait minutes for an answer. It starts the job, gets an id, and asks for the state:

![The browser starts a job on one server and asks any server for its state, which is in the database](diagrams/long-running-job.png)

```csharp
using CommonLibraries.AspNetCore.LongPollingJobs;

public class ImportJob(StoreDbContext db) : Job<ErrorCode, ImportInput, ImportProgress, ImportResult>
{
    protected override async Task<ImportResult> Work(ImportInput context, CancellationToken cancelToken)
    {
        // ...
        await ReportProgress(new ImportProgress(done, total));
        // ...
        return new ImportResult(total);
    }
}
```

```csharp
[HttpPost]
public Task<LongPollingJobInfoDTO<ErrorCode, ImportInput, ImportProgress, ImportResult>> Start(ImportInput input) =>
    jobs.StartJob<ImportJob, ImportInput, ImportProgress, ImportResult>(input);

[HttpGet("{id}")]
public Task<LongPollingJobInfoDTO<ErrorCode, ImportInput, ImportProgress, ImportResult>?> Get(Guid id) =>
    jobs.GetJobInfo<ImportInput, ImportProgress, ImportResult>(id);
```

`jobs` is an `ILongPollingJobService<ErrorCode>`. A function is enough for a small job: `StartLambdaJob`.

To set it up, let your context implement `ILongPollingJobsDbContext`, add a migration for its table, and register it:

```csharp
builder.Services.Common().AddLongPollingJobs<ErrorCode, StoreDbContext>(options =>
{
    options.DefaultJobTimeout = TimeSpan.FromMinutes(30);
    options.CancelWatchInterval = TimeSpan.FromSeconds(5);
    options.CacheOptions = CacheOptions.WithAbsoluteExpirationRelativeToNow(TimeSpan.FromMinutes(10)); // CommonLibraries.AspNetCore.Cache
});
```

This needs [`AddMvcFilters`](errors-and-logging.md) with `SetUnhandledExceptionHandler`, and `CacheOptions` needs a
registered [cache](caching.md). A job is stopped after 10 minutes when neither its start nor the options say otherwise.

- The answers wait up to 2 seconds (`JobStatusResponseHoldback`) for a job to end. Short jobs need one request, and a page
  can ask again at once without flooding the server.
- A job has its own services, so it does not matter that the request has ended.
- Errors are those of a request: an `AppException` reaches the caller, others go through the handler of
  `AddMvcFilters`. The response has the status 200 then, with `status` `Error` and the error in `error`.
- An unknown id gives null, which ASP.NET Core sends as 204.
- `RequestCancelAsync` stops a job. With `CancelWatchInterval` it works from every server, otherwise only from the one that
  runs the job.
- With `CacheOptions`, most questions for the state do not reach the database. With several servers, the
  [cache](caching.md) must be a shared one.
- The input and the result are stored as JSON and stay there. Delete old rows yourself, and check that the caller may see
  the job: the service does not know who started it.
- A job is not continued after a restart. Its state then stays `Running`; a clean-up at the start can mark such rows.
