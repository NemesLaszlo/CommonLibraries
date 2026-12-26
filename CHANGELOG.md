# Changelog

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Security

- Line breaks and other control characters except tabs are encoded in the logged URL, headers and method of a request, also
  in the lines of ASP.NET Core. A caller could change how a log looks in a terminal.
- `UseFrontend` no longer redirects to another site when an application trusts `X-Forwarded-Prefix` from everyone.

## [1.0.0] - 2026-12-23

First release.

- **CommonLibraries.Core**: `AppDbContext` with schemas and entities that configure themselves, migrations under a lock,
  random test data, paging and ordering of queries, application errors, copying between models and DTOs, encryption of
  short texts.
- **CommonLibraries.AspNetCore**: start-up builders, error handling and input validation, logging without credentials,
  security headers, CORS, frontend hosting, scheduled and long-running jobs, a memory cache, database commands, updates of
  `appsettings.json`, Razor views as text.
- **CommonLibraries.Caching**: the same cache on Redis, SQL Server, PostgreSQL or MySQL.

[Unreleased]: https://github.com/NemesLaszlo/CommonLibraries/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/NemesLaszlo/CommonLibraries/releases/tag/v1.0.0
