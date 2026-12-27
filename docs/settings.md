# Settings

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
| `HttpSettings:Urls` | `ConfigureListenUrls()` |
| `HttpSettings:Cors` | `AddCors(cors => cors.SetDefault(configuration))`, see [Browser](browser.md) |
| `HttpSettings:PublicUrl`, `HttpSettings:TrustedProxies` | `AddAccounts(...)`, see [the settings file](login-settings.jsonc) |
| `LoginSettings` | `AddAccounts(...)`, see [the settings file](login-settings.jsonc) |
| `SecurityHeaders` | `AddSecurityHeaders(configuration)`, see [Browser](browser.md) |
| `CacheSettings` | `Cache.AddCache(configuration)`, see [Caching](caching.md) |
| `Serilog` | `ConfigureStandardLogging()`, see [Errors and logging](errors-and-logging.md) |

The sample has all but those of `AddAccounts` in one [template](../samples/BookStore/appsettings.template.json).
