# Changelog

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added

- `SettingsReader` finds every mistake in the settings at the start, without showing the values.
- `AddDatabase` and `MigrateDatabaseAsync`: the installation chooses the database engine, in the section `ConnectionStrings`.
- `/health/live` and `/health/ready`, with `Common().Health` and `MapHealth()`.
- `AddJobRuns`: one of several servers does the work of a scheduled job.
- `BeginAsync`, `TrySaveUniqueAsync`, `UtcConverter`, `LogLimit` and `[PlainText]`.

### Fixed

- Settings on the command line with an empty value, a line break or a name of one letter no longer stop the application.
- `AddBaseServices` works without `AddControllersWithViews` in Development too.
- A missing template of the settings is no longer logged as an error.
- An `appsettings.json` that is marked as hidden or system gives its settings also when there is nothing to update.
- `RequestCancelAsync` answers `NotRunning` for a long-running job that has just ended. Around the end it could answer
  `CanceledOnThisNode`, although the job kept its result.

## [1.0.2] - 2026-12-26

### Security

- **CommonLibraries.Caching** uses MySqlConnector 3.1.0, which closes three security holes. The connection could trust a
  server with a wrong certificate, and could send Windows credentials to it:
  [GHSA-7mx5-fvfm-f6jj](https://github.com/mysql-net/MySqlConnector/security/advisories/GHSA-7mx5-fvfm-f6jj),
  [GHSA-w59r-f6h9-v29h](https://github.com/mysql-net/MySqlConnector/security/advisories/GHSA-w59r-f6h9-v29h),
  [GHSA-jx6c-6rxp-3j2m](https://github.com/mysql-net/MySqlConnector/security/advisories/GHSA-jx6c-6rxp-3j2m).

  With `SslMode=VerifyCA` or `VerifyFull`, connections that worked before can fail now, for example when the certificate of
  the server is revoked. Read the [notes of MySqlConnector](https://github.com/mysql-net/MySqlConnector/releases/tag/3.1.0)
  before the update. Projects without the MySQL cache are not affected.

## [1.0.1] - 2026-12-26

### Security

- Line breaks and other control characters except tabs are encoded in the logged URL, headers and method of a request, also
  in the lines of ASP.NET Core. A caller could change how a log looks in a terminal.
- `UseFrontend` no longer redirects to another site when an application trusts `X-Forwarded-Prefix` from everyone.

### Changed

- **CommonLibraries.Caching** uses MySqlConnector 3.0.0 instead of 2.6.2. A project that references version 2 itself has to
  update it too.
- Microsoft's packages for Entity Framework Core, the caches and cryptography are at 10.0.16.

## [1.0.0] - 2026-12-23

First release.

- **CommonLibraries.Core**: `AppDbContext` with schemas and entities that configure themselves, migrations under a lock,
  random test data, paging and ordering of queries, application errors, copying between models and DTOs, encryption of
  short texts.
- **CommonLibraries.AspNetCore**: start-up builders, error handling and input validation, logging without credentials,
  security headers, CORS, frontend hosting, scheduled and long-running jobs, a memory cache, database commands, updates of
  `appsettings.json`, Razor views as text.
- **CommonLibraries.Caching**: the same cache on Redis, SQL Server, PostgreSQL or MySQL.

[Unreleased]: https://github.com/NemesLaszlo/CommonLibraries/compare/v1.0.2...HEAD
[1.0.2]: https://github.com/NemesLaszlo/CommonLibraries/compare/v1.0.1...v1.0.2
[1.0.1]: https://github.com/NemesLaszlo/CommonLibraries/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/NemesLaszlo/CommonLibraries/releases/tag/v1.0.0
