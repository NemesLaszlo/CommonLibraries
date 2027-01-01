# CommonLibraries

![CommonLibraries logo](assets/icon.png)

**The parts that every ASP.NET Core application needs, written once**

[![CI](https://github.com/NemesLaszlo/CommonLibraries/actions/workflows/ci.yml/badge.svg)](https://github.com/NemesLaszlo/CommonLibraries/actions/workflows/ci.yml)
[![CodeQL](https://github.com/NemesLaszlo/CommonLibraries/actions/workflows/codeql.yml/badge.svg)](https://github.com/NemesLaszlo/CommonLibraries/actions/workflows/codeql.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10-512bd4)](https://dotnet.microsoft.com/download)
[![License: PolyForm Noncommercial](https://img.shields.io/badge/license-PolyForm%20Noncommercial-blue)](LICENSE)

Error responses, paging, migrations, background jobs, caching, security headers: most web applications need them, and
most write them again. These three libraries hold them as separate parts. You add them to a solution as a git submodule
and switch on the ones you want.

```csharp
using CommonLibraries;

var builder = WebApplication.CreateBuilder(args);
builder.Common().ConfigureStandardLogging();
builder.Services.AddControllers();
builder.Services.Common().AddBaseServices();
builder.Services.Common().AddMvcFilters(filters => filters
    .SetUnhandledExceptionHandler(_ => new AppException<ErrorCode>(ErrorCode.Unexpected, "Something went wrong.")));

var app = builder.Build();
app.Common().UseSecurityHeaders();
app.MapControllers();
app.Run();
```

```csharp
using CommonLibraries.Core.Pagination;

[HttpGet]
public Task<PaginationDTO<BookDTO>> Get([FromQuery] SimpleQueryInputDTO<BookOrder> query, CancellationToken cancelToken) =>
    db.Books.PerformQuery(query, books => books.Select(b => b.Convert<BookDTO>()), cancelToken, tieBreaker: nameof(Book.Id));
```

## What is in it

| You need | You get | Guide |
|---|---|---|
| The same error response everywhere | `AppException` with your own error codes, filters for exceptions and invalid input | [Errors and logging](docs/errors-and-logging.md) |
| Logs without credentials | Serilog setup that hides tokens in URLs and headers, log levels you can change at run time | [Errors and logging](docs/errors-and-logging.md) |
| Lists with pages and order | `PerformQuery` for EF Core and for lists in memory | [Queries and DTOs](docs/queries.md) |
| Migrations when several servers start | One server migrates, the others wait; one set of migrations for any schema | [Database](docs/database.md) |
| Database work from the command line | `database migrations`, `copy` to another engine, `clear`, `populate` | [Database](docs/database.md) |
| Work on a schedule | Jobs with times and filters from the settings, changed without a restart | [Jobs](docs/jobs.md) |
| Work that outlives a request | Jobs with progress, result, timeout and cancellation, on any number of servers | [Jobs](docs/jobs.md) |
| A cache | One interface for memory, Redis, SQL Server, PostgreSQL and MySQL, chosen in the settings | [Caching](docs/caching.md) |
| Safe defaults for browsers | Security headers with a nonce for each request, CORS, hosting of a built frontend | [Browser](docs/browser.md) |
| People to sign in | Passwords, the directory of a company, Windows, Microsoft, Google and Okta, switched on in the settings | [Sign-in](docs/sign-in.md) |
| To say who may do what | Permissions of your own that include others, one for each endpoint | [Permissions](docs/permissions.md) |
| To know who changed what | An audit whose entries are saved with the change, with a search and a download | [Audit](docs/administration-audit.md) |
| To know what went wrong for whom | The errors of the API on a page for administrators, stored in the background | [API errors](docs/administration-api-errors.md) |
| To read the log without a login on the server | Log files with a page for administrators: read, search by request, download | [Log files](docs/administration-log-files.md) |
| To see how the application is doing | A status page with the version, the database, health checks and jobs, and with lines of your own | [Status](docs/administration-status.md) |
| Settings that administrators change | A page for the settings you choose, checked by the rules of their class, on all servers without a restart | [App configuration](docs/administration-app-configuration.md) |
| Settings files that keep up | New settings are added to the `appsettings.json` of an installation, with their comments | [Settings](docs/settings.md) |

## How it fits together

[![Your application calls the Common() builders. CommonLibraries.Caching uses CommonLibraries.AspNetCore, which uses CommonLibraries.Core](docs/diagrams/architecture.png)](docs/architecture.md)

Take only what you use: a console program or a worker needs `Core` alone (and the ASP.NET Core runtime), a web
application adds `AspNetCore`, and `Caching` brings the clients of the cache servers. [Architecture](docs/architecture.md) tells more.

## Add it to your solution

It targets .NET 10 (LTS). The libraries are used as source, not as NuGet packages.

```bash
git submodule add https://github.com/NemesLaszlo/CommonLibraries.git submodules/CommonLibraries
dotnet sln add --include-references false submodules/CommonLibraries/CommonLibraries.Core submodules/CommonLibraries/CommonLibraries.AspNetCore
dotnet add YOUR_PROJECT reference submodules/CommonLibraries/CommonLibraries.AspNetCore
```

[Getting started](docs/getting-started.md) goes on from there: the three steps of the start-up code, updating, and cloning
in a pipeline.

## Settings to copy

[CommonLibraries.AspNetCore](CommonLibraries.AspNetCore/appsettings.sample.json),
[CommonLibraries.Caching](CommonLibraries.Caching/appsettings.sample.json),
[CommonLibraries.Accounts](CommonLibraries.Accounts/appsettings.sample.json) and
[CommonLibraries.Administration](CommonLibraries.Administration/appsettings.sample.json) each have an `appsettings.sample.json`
with every setting, its possible values, its default and an example. Copy the sections you need into the `appsettings.json`
of your application and change the values. [Settings](docs/settings.md) has the steps.

## See it run

[samples/BookStore](samples/BookStore) uses all three libraries, with an SQLite file as its database:

```bash
git clone https://github.com/NemesLaszlo/CommonLibraries.git
cd CommonLibraries/samples/BookStore
dotnet run
```

Then open <http://localhost:5080>.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Report security problems
[privately](https://github.com/NemesLaszlo/CommonLibraries/security/advisories/new). Changes are listed in the
[changelog](CHANGELOG.md).

## License

Copyright (c) 2026 László Nemes. The source is available under the
[PolyForm Noncommercial License 1.0.0](LICENSE): you may use, change and share it for noncommercial purposes, such as
personal projects, study, research, and work in schools, charities and public institutions, as long as you keep the
copyright notice.

**Commercial use needs a separate license.** Open an [issue](https://github.com/NemesLaszlo/CommonLibraries/issues) to ask
for one.

`.claude/skills/unslop` is third-party material under the MIT License in its folder. It is not part of the libraries.
