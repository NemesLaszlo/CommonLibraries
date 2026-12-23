# Architecture

![Your application calls the Common() builders. CommonLibraries.Caching uses CommonLibraries.AspNetCore, which uses CommonLibraries.Core](diagrams/architecture.png)

## Three projects

- **CommonLibraries.Core** has what a service needs without HTTP. A worker or a console program can use it alone. It
  needs the ASP.NET Core runtime to be installed, but no web server.
- **CommonLibraries.AspNetCore** has what needs a web application. Its only packages besides Core are Serilog and
  CommandLineParser.
- **CommonLibraries.Caching** adds the cache servers. It is a project of its own because it brings their client libraries.

## Principles

- **You call it, it does not take over.** Nothing registers itself, scans assemblies or replaces ASP.NET Core's own
  parts. The start-up code shows everything that is on.
- **One folder, one feature.** Each folder has its code, its settings and the methods that switch it on.
- **What you call most is in one namespace.** `using CommonLibraries;` is enough for start-up code, extension methods and
  errors. Other types are in the namespace of their folder.
- **The application owns its words.** Error codes, texts, tables and schedules come from you. The libraries define the
  form.
- **Several servers are normal.** Migrations take a lock, a job's state is in the database, and a cache can be shared.
- **Settings are read by the framework.** URLs, logging, headers, CORS, caches and jobs take their settings from
  `IConfiguration`, so environment variables and user secrets work as everywhere in ASP.NET Core.

The diagrams are drawn with [draw.io](https://www.drawio.com/). To change one, edit the `.drawio` file in `docs/diagrams`
and export it as PNG.
