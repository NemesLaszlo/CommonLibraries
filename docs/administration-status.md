# Status

One page for administrators that says how the application is doing: which version runs since when and on what, whether the database
answers, how people sign in, when each job ran, and what your application adds.

![The page of the administrators asks the load balancer, which gives the request to one node, here web-1. The status of this node asks all its parts at once, for five seconds at most: the application, jobs and log files, the health checks, the database, and the lines that your application adds. The other node, web-2, is not asked](diagrams/administration-status.png)

A part that fails, or does not answer within five seconds, has a line that says so. The others are there all the same.

## Install

The page is a part of **CommonLibraries.Administration**. When the [audit](administration-audit.md#install) is there, the status is too.
Give the people who may open it the permission `StatusReader`. `SuperAdmin` includes it.

They see the operating system, the user of the process, and the server and the name of the database. That is not secret, but it helps
somebody who wants to break in, so give the permission only to people who look after the application.

## Read it

`GET /api/administration/status`, for signed-in users with `StatusReader`:

```json
{
  "server": "web-1",
  "at": "2026-05-01T12:00:00Z",
  "sections": [
    {
      "name": "Jobs",
      "lines": [
        { "name": "State", "subject": "Stock", "value": "Waiting", "type": "Text", "state": "None" },
        { "name": "LastRun", "subject": "Stock", "value": "2026-05-01T03:30:02.0000000Z", "type": "Time", "state": "Error" }
      ]
    }
  ]
}
```

- `server` is the node that answered. In multi-node installations, another one may answer the next time.
- `name` is a fixed word, and the page has the text for it in each language. `subject` is a name to show as it is, such as that of a job.
- `type` says how to read `value`: `Text`, `Number`, `Time` in UTC (empty for never), `Duration` in seconds, or `YesNo` with `true` and
  `false`.
- `state` is `None` for a line that only informs, `Ok`, `Warning` for what somebody should look at, or `Error` for what does not work.

## What it shows

| Section | Lines | About |
|---|---|---|
| `Application` | `Name`, `Version`, `Environment`, `Started`, `RunningFor`, `Requests` since the start, `Runtime`, `OperatingSystem`, `Architecture`, `User` of the process, `Processors`, `MemoryBytes`, `MemoryLimitBytes` | This node |
| `Database` | `Engine`, `Server`, `Name`, `Connected`, `Version`. For SQLite no server, and the name is that of the file | All nodes; `Connected` is this node |
| `Login` | `Methods` that are on, `RegistrationOpen`. With a company directory also `DirectoryAnswers` and `DirectoryAsked`, once this node has asked it | All nodes; the directory is this node |
| `Health` | `Check` with the result of each health check: `Healthy`, `Degraded` or `Unhealthy` | This node |
| `Jobs` | For each job its `State` (`NotStarted`, `Off`, `Waiting` or `Running`), `LastRun` and `NextRun`. The last run is an `Error` when it failed; the reason is in the log | This node |
| `AppConfig` | `LogLevels`, `UseStored`, `Changed`, `Ignored`, `UpToDate`: see [app configuration](administration-app-configuration.md#in-detail) | This node |
| `ApiErrors` | `NotStoredInLastHour`: errors that are only in the log | This node |
| `LogFiles` | `Enabled`, `Reason`, `OwnServerName`, `Searchable`, `Files`, `Bytes`: see [log files](administration-log-files.md) | This node; the files are those in its folder |
| `Status` | `NotAvailable` with the part that did not answer: `Failed` or `Late`. The reason is in the log | This node |

`Version` is the `InformationalVersion` of the application: `<Version>` of its project, and behind a `+` the commit it was built from.

`Health` appears when the application has health checks (`AddHealthChecks`). Their descriptions are not shown, because these can have
addresses in them.

## Add lines of your own

```csharp
public class ShopStatus(IShopDbContext db) : IStatusSource
{
    public async Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken)
    {
        var open = await db.Orders.CountAsync(o => !o.Paid, cancelToken);
        return [StatusLine.Number("Shop", "OpenOrders", open, open > 100 ? StatusState.Warning : StatusState.None)];
    }
}
```

```csharp
builder.Services.Common().AddAdministration<ErrorCode, AppDbContext>(builder.Configuration, errors => ..., administration => administration
    .AddStatus<ShopStatus>());
```

The class can ask for every service that a controller can. For one of several things, add its name:
`StatusLine.YesNo("Shop", "Open", true) with { Subject = "Vienna" }`.

**Never put a password, a key, a connection string or a path into a line.** The page hides the credentials in addresses, as the
[log](errors-and-logging.md#logging) does, but cannot recognize a password that stands alone.

## Check that it works

1. Sign in as an administrator, and open `/api/administration/status` in the browser.
2. `Connected` in the section `Database` is `true`, and `server` is the name of this computer or container.

| Problem | Reason |
|---|---|
| The answer is 403 | The account has no `StatusReader` |
| Every job is `NotStarted` | The application does not call `InitializeHostedJobs`: see [jobs](jobs.md) |
| A section is missing and `NotAvailable` is there | The part did not answer within five seconds, or failed. Look for "The status page has no lines of" in the log |

## In detail

- **Nothing is stored.** Every request asks again, and the health checks run each time.
- **All sources are asked at the same time**, each with its own scope. So one that is late does not hold up the others, and a database
  context is never used by two.
- **When the database is away**, the page does not open, because every request reads the permissions of the account there. Look at the log
  then, or at the health checks of the application. `Connected` is `false` only when the connection breaks while the page is put together.
- **The connection string** is never shown: only the server and the name of the database, without its user and password.
- **`Requests`** counts all requests that reached this node since its start, also those for files and health checks.
- **`MemoryBytes`** is what the process uses. `MemoryLimitBytes` is the most that .NET takes: in a container its limit, otherwise the memory
  of the computer.
- **A run of a job** that was cancelled because the application stopped is not a last run.
