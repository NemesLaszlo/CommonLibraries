# Health

Kubernetes, Docker and load balancers ask each server how it is. Two addresses answer:

| Address | Meaning | Use it to |
|---|---|---|
| `/health/live` | The process answers | restart a server that hangs |
| `/health/ready` | What the server needs answers too | send requests only to servers that can handle them |

```csharp
builder.Services.Common().Health.AddDatabaseCheck<StoreDbContext, Book>(); // reads from the table of Book
builder.Services.Common().Health.AddCacheCheck();
builder.Services.Common().Health.AddOptionalCheck<FileStoreCheck>("files"); // an IHealthCheck of yours
// ...
app.MapHealth();
```

```json
{ "status": "Degraded", "checks": { "database": "Healthy", "cache": "Degraded", "files": "Healthy" } }
```

- **What the server needs** is added with `AddCheck` or `AddDatabaseCheck`. While it is away, the status is 503 and `Unhealthy`.
- **What it can do without** is added with `AddOptionalCheck` or `AddCacheCheck`. While it is away, the status is 200 and `Degraded`. All
  servers share a cache, so with a 503 all of them would lose their requests at the same moment.
- The database check reads from a table, which may be empty. It fails until the database is migrated.
- A check that you need has 5 seconds, an optional one 0.8. Kubernetes waits one second for an answer unless `timeoutSeconds` says more.
- The checks run at most once in 5 seconds, however many ask.
- A server that is about to stop answers 503, so it gets no new requests.
- Nobody needs a login for the two addresses. The reason of a failure is only in the log.

The checks are those of [ASP.NET Core](https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks). Others that the
application adds with `AddHealthChecks()` do not count for `/health/ready`.

```yaml
livenessProbe:
  httpGet: { path: /health/live, port: 8080 }
readinessProbe:
  httpGet: { path: /health/ready, port: 8080 }
  timeoutSeconds: 6
```
