# Settings

## Samples to copy

Each library has a file with every setting it reads: what it does, the possible values, the default, an example, and a
warning where a wrong value hurts.

| Sample | Sections |
|---|---|
| [CommonLibraries.AspNetCore](../CommonLibraries.AspNetCore/appsettings.sample.json) | `HttpSettings` with the listen addresses and CORS, `Serilog`, `SecurityHeaders`, and the form of a job |
| [CommonLibraries.Caching](../CommonLibraries.Caching/appsettings.sample.json) | `CacheSettings` |
| [CommonLibraries.Accounts](../CommonLibraries.Accounts/appsettings.sample.json) | `LoginSettings`, and `HttpSettings` with the public address and the proxies |
| [CommonLibraries.Administration](../CommonLibraries.Administration/appsettings.sample.json) | `Administration`: the audit, API errors, log files and the settings that administrators change. `ConfigSync` for multi-node installations |

To use one:

1. Copy the sections you need, with their comments, into the `appsettings.json` of your application. ASP.NET Core reads
   comments in this file. If your application ships an `appsettings.template.json` ([see below](#new-settings-for-old-installations)),
   copy them there too.
2. A section can stand in the file only once. If you have `HttpSettings` already, add the new settings inside it.
3. Change the values. You can leave out every setting whose default fits; `(Required)` marks those that have none.
4. Keep passwords and connection strings out of the file: set them as environment variables, with two underscores between the
   parts of the name, such as `CacheSettings__RedisCacheSettings__Configuration`.

The samples are documentation. No application reads them, and a build does not copy them.

Settings that administrators change while the application runs are on a [page of their own](administration-app-configuration.md). What they save
wins over the file and the environment variables.

Frontends, long-running jobs and error responses have no section, because an application sets them in code.

## New settings for old installations

An application that customers install has an `appsettings.json` on every machine, with values nobody may overwrite. When a
new version brings new settings, someone has to add them there. `ConfigureAppSettingsPatch` does it at the start:

```csharp
builder.Common().ConfigureAppSettingsPatch(); // the first call, before anything reads the configuration
```

Ship an `appsettings.template.json` with every setting of the version, its default and a comment. At the start, the file of
the installation becomes the template with the old values filled in:

```jsonc
// template                               // installation, before        // installation, after
{                                         {                             {
  // Where the application listens          "Port": 8080                  // Where the application listens
  "Port": 5000,                           }                               "Port": 8080,
  // Seconds before a query stops                                         // Seconds before a query stops
  "Timeout": 30                                                           "Timeout": 30
}                                                                       }
```

- Names, order and comments come from the template. Values, and whole lists, come from the installation.
- A comment above a setting, or after its value on the same line, stays with it. One after an opening `{` moves to the line
  below.
- Settings that only the installation has stay, at the end of their object. `RemoveUnknownSettings` removes them.
- A setting that changed its kind, such as a text that became an object, gets the new default.
- The old file is copied to `appsettings.json.backup.<time>` first. It holds the same secrets as the original.
- During development this also changes the file in your project. Add `appsettings.json.backup.*` to `.gitignore`.
- Without a template nothing happens, except for an entry in the list below.
- If the file cannot be written, for example in a container, the application uses the new settings from memory.
- If the result would not be a valid configuration, nothing is changed and the application starts with what it has.

This runs before there is a log. To see what happened, write it out afterwards:

```csharp
using CommonLibraries.AspNetCore.Services.AppSettingsPatch;

app.Services.GetRequiredService<IAppSettingsPatchService>().LogEntries(app.Logger);
```

## URLs

```csharp
builder.Common().ConfigureListenUrls();
```

Listens on the addresses in `HttpSettings:Urls`. Without the setting, ASP.NET Core's own (`ASPNETCORE_URLS`, `--urls`)
apply.

## All sections

| Section | Read by |
|---|---|
| `HttpSettings:Urls` | `ConfigureListenUrls()`, see [the sample](../CommonLibraries.AspNetCore/appsettings.sample.json) |
| `HttpSettings:Cors` | `AddCors(cors => cors.SetDefault(configuration))`, see [Browser](browser.md) |
| `HttpSettings:PublicUrl`, `HttpSettings:TrustedProxies` | `AddAccounts(...)`, see [its sample](../CommonLibraries.Accounts/appsettings.sample.json) |
| `LoginSettings` | `AddAccounts(...)`, see [its sample](../CommonLibraries.Accounts/appsettings.sample.json) |
| `Administration` | `AddAdministration(...)`, see [its sample](../CommonLibraries.Administration/appsettings.sample.json) |
| `ConfigSync` | `AddAdministration(...)`, for [multi-node installations](administration-app-configuration.md#settings) |
| `SecurityHeaders` | `AddSecurityHeaders(configuration)`, see [Browser](browser.md) |
| `CacheSettings` | `Cache.AddCache(configuration)`, see [Caching](caching.md) |
| `Serilog` | `ConfigureStandardLogging()`, see [Errors and logging](errors-and-logging.md) |
| A section of your choice for each job | `AddHostedJob<TJob, TSettings>()`, see [Jobs](jobs.md) |

The sample application has all but those of `AddAccounts` and `AddAdministration` in one [template](../samples/BookStore/appsettings.template.json).
