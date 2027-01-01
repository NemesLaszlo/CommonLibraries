# Settings

## Samples to copy

A library has a file with every setting it reads: what it does, the possible values, the default, an example, and a
warning where a wrong value hurts.

| Sample | Sections |
|---|---|
| [CommonLibraries.Accounts](../CommonLibraries.Accounts/appsettings.sample.json) | `LoginSettings`, and `HttpSettings` with the public address and the proxies |

To use one:

1. Copy the sections you need, with their comments, into the `appsettings.json` of your application. ASP.NET Core reads
   comments in this file. If your application ships an `appsettings.template.json` ([see below](#new-settings-for-old-installations)),
   copy them there too.
2. A section can stand in the file only once. If you have `HttpSettings` already, add the new settings inside it.
3. Change the values. You can leave out every setting whose default fits; `(Required)` marks those that have none.
4. Keep passwords and connection strings out of the file: set them as environment variables, with two underscores between the
   parts of the name, such as `LoginSettings__Directory__Password`.

The samples are documentation. No application reads them, and a build does not copy them.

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
- Without a template, as usual during development, nothing happens. The list below says so.
- If the file cannot be written, for example in a container, the application uses the new settings from memory.
- A file that is marked as hidden or system is not changed. ASP.NET Core does not read such files, so the application gets the
  settings from memory too.
- If the result would not be a valid configuration, nothing is changed and the application starts with what it has.

This runs before there is a log. To see what happened, write it out afterwards:

```csharp
using CommonLibraries.AspNetCore.Services.AppSettingsPatch;

app.Services.GetRequiredService<IAppSettingsPatchService>().LogEntries(app.Logger);
```

## Find every mistake at once

.NET stops at the first setting that it cannot read, and some it ignores: with `"DayFilter": [ "Tusday" ]`, a job runs every day.
`SettingsReader` reads the settings before anything uses them, and collects all mistakes:

```csharp
using CommonLibraries.Core.Settings;

var settings = new SettingsReader(builder.Configuration);
var mail = settings.ReadSection<EmailSettings>("EmailSettings");
if (mail.Enabled)
    settings.Require("EmailSettings:Enabled is true", "EmailSettings:SmtpHost", "EmailSettings:FromEmail");
if (settings.ReadChoice<StoreType>("FileStorage:Type") == StoreType.S3)
    settings.Require("FileStorage:Type is \"S3\"", "FileStorage:S3:Bucket");

foreach (var problem in settings.Problems)
    Console.Error.WriteLine($"The application cannot start: {problem}");
if (settings.Problems.Count > 0)
    return 1;
```

```
The application cannot start: EmailSettings:SmtpPort has to be a whole number.
The application cannot start: FileStorage:Type is "S3", but FileStorage:S3:Bucket is empty.
```

- `ReadSection` compares each value with the type of its property, also in lists and in classes inside the class. The sentence never has
  the value, because that can be a password. Settings that the class does not have are fine.
- An enum is read by name. A number is a mistake, because nobody can see what it means.
- A property that is not nullable may not be `null` in the file.
- `ReadChoice` is for one setting, and its sentence has the wrong text.
- `AddProblem` adds what only the application can find.
- The section of the [database](database.md#an-engine-chosen-by-the-installation) and the
  [scheduled jobs](jobs.md#one-server-for-each-run) have a check of their own.

## URLs

```csharp
builder.Common().ConfigureListenUrls();
```

Listens on the addresses in `HttpSettings:Urls`. Without the setting, ASP.NET Core's own (`ASPNETCORE_URLS`, `--urls`)
apply.

## All sections

| Section | Read by |
|---|---|
| `ConnectionStrings` | `AddDatabase(...)`, see [Database](database.md#an-engine-chosen-by-the-installation) |
| `HttpSettings:Urls` | `ConfigureListenUrls()` |
| `HttpSettings:Cors` | `AddCors(cors => cors.SetDefault(configuration))`, see [Browser](browser.md) |
| `HttpSettings:PublicUrl`, `HttpSettings:TrustedProxies` | `AddAccounts(...)`, see [its sample](../CommonLibraries.Accounts/appsettings.sample.json) |
| `LoginSettings` | `AddAccounts(...)`, see [its sample](../CommonLibraries.Accounts/appsettings.sample.json) |
| `SecurityHeaders` | `AddSecurityHeaders(configuration)`, see [Browser](browser.md) |
| `CacheSettings` | `Cache.AddCache(configuration)`, see [Caching](caching.md) |
| `Serilog` | `ConfigureStandardLogging()`, see [Errors and logging](errors-and-logging.md) |

The sample application has all but those of `AddAccounts` in one [template](../samples/BookStore/appsettings.template.json).
