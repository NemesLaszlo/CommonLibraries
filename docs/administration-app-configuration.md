# App configuration

Some settings belong to the people who run the application, not to those who install it: its name, how long the audit is kept, a limit
of your own. This page changes them while the application runs. Nobody edits a file or restarts a server.

![An administrator saves a setting on the node web-1. The database gets the value, the next version number and an entry of the audit in one transaction. Web-1 uses the value at once. Web-2 asks for the version number every 10 seconds, and loads the values when it is a new one](diagrams/administration-app-configuration.png)

In multi-node installations, the job `ConfigSync` brings a saved setting to the other nodes, within 10 seconds.

A saved setting wins over `appsettings.json` and over environment variables. A reset brings the value of the file back. The
[audit](administration-audit.md) says who changed what, and is saved together with the change.

## Install

The page is a part of **CommonLibraries.Administration**. When the [audit](administration-audit.md#install) is there, it works already:
it has the name and the links of the application, the times after which old entries are deleted, and the levels of the log. It is for
`SuperAdmin` only.

To put settings of your own on it:

1. Write a class with the defaults and the rules:

   ```csharp
   public class DeliverySettings
   {
       /// <summary>The most orders that one courier gets in a day.</summary>
       [Range(1, 50)]
       public int PerDay { get; set; } = 20;

       /// <summary>Where customers see the state of their delivery. Empty: no link.</summary>
       [MaxLength(300), WebLink]
       public string TrackingUrl { get; set; } = "";
   }
   ```

2. Name those that administrators change:

   ```csharp
   builder.Services.Common().AddAdministration<ErrorCode, AppDb>(builder.Configuration, "logs", error => ...,
       admin => admin.AddSettings<DeliverySettings>("DeliverySettings", s => s.PerDay, s => s.TrackingUrl));
   ```

   The library binds the class to its section, so the application does not call `Configure<DeliverySettings>` any more.
3. Read them with `IOptionsMonitor`, each time you need one:

   ```csharp
   public class CourierService(IOptionsMonitor<DeliverySettings> delivery)
   {
       public bool HasRoom(int orders) => orders < delivery.CurrentValue.PerDay;
   }
   ```

   `IOptions<T>` never follows a saved value: it keeps the one it had when somebody asked for it first.

Four things to know about the class:

- **Its rules count everywhere.** `[Range]`, `[MaxLength]`, `[Required]`, `[WebLink]` and `IValidatableObject` check the page and the
  file alike. With a wrong value in the file, the application does not start. A rule that is somewhere else, such as in an
  `IValidateOptions` of your own, is unknown to the page: it would save a value that the application cannot read.
- **Keep the names.** A value is stored under its full name, such as `DeliverySettings:PerDay`. When you rename the property or the
  section, the saved value does not count any more.
- **Possible types** are `bool`, `int`, `long`, `decimal`, `string`, `TimeSpan` and an enum. Lists stay in the file.
- **No passwords and no keys.** Everybody who opens the page sees the values, and the database has them as plain text. The start stops
  when the name of a setting is that of a credential. When the value is private but no secret, put `[AuditWithoutValues]` on the
  property: the audit then says only that it changed.

## Use it

Both at `api/administration/app-config`, for signed-in users with `SuperAdmin`:

| Request | Answer |
|---|---|
| `GET` | All settings with their values and rules |
| `PUT` | Saves, and answers with the new state |

```json
{
  "answeredBy": "web-1", "version": 12, "useStored": true, "unknown": [],
  "groups": [ { "name": "DeliverySettings", "fields": [ {
    "name": "DeliverySettings:PerDay", "type": "Number", "value": 30, "default": 20, "stored": true, "ignored": null, "withoutValues": false,
    "min": 1, "max": 50, "maxLength": null, "required": false, "choices": null
  } ] } ]
}
```

| Field | Holds |
|---|---|
| `answeredBy` | The name of the node that answers |
| `version` | Goes up with each save. Send it back with yours |
| `useStored` | `false` when this node ignores what was saved, see [Settings](#settings) |
| `unknown` | Names of saved settings that this version of the application does not have. A reset removes them |
| `type` | `YesNo`, `Number`, `Decimal`, `Text`, `Choice` or `Duration`. The value of a duration is a number of seconds |
| `value`, `default` | The value that counts, and the one that would count after a reset |
| `stored` | True when somebody saved a value |
| `ignored` | Null, or why the saved value does not count, as a sentence |
| `min`, `max`, `maxLength`, `required`, `choices` | The rules of the class, for the input on the page |

What was saved is the same on all nodes, because it comes from the database. `useStored` and `default` are those of the node that answers:
they come from its own file and environment. So give all nodes the same settings file.

The page has the labels and explanations. To save, send only what changed:

```json
{
  "version": 12,
  "values": { "DeliverySettings:PerDay": 40 },
  "reset": [ "DeliverySettings:TrackingUrl" ],
  "resetAll": false
}
```

All of it is saved, or nothing. Two answers need a reaction on the page:

| Error | Meaning |
|---|---|
| `InvalidInput` | `details` has a list of sentences for each wrong setting, by its full name |
| `ChangedMeanwhile` | Somebody else saved in the meantime. Load the page again and show what is there now |

| Kind in the audit | When |
|---|---|
| `AppConfigChanged` | Somebody saved new values. One entry has all changes with the old and the new value |
| `AppConfigReset` | Somebody only reset settings |

## Settings

The library offers these on the page:

| Setting | Type | Default | Description |
|---|---|---|---|
| `Administration:App:Name` | Text | the name in the code | The name that people see. On the page, empty stands for the one in the code |
| `Administration:App:PrivacyUrl`, `TermsUrl`, `ContactUrl` | Text | none | Links that the pages of the application show |
| `Administration:Audit:KeepFor` | Time | `365.00:00:00` | How long an entry of the audit is kept |
| `Administration:ApiErrors:KeepFor` | Time | `90.00:00:00` | How long an error of the API is kept |
| `Serilog:MinimumLevel:Default` | Choice | `Information` | From which level on the log has an entry |
| `Serilog:MinimumLevel:Override:Microsoft`, `:System` | Choice | the level of `Default` | The same for the libraries of Microsoft and of .NET |

The levels are there when the application logs with [`ConfigureStandardLogging()`](errors-and-logging.md#logging). At `Debug` the log
has the headers of requests, so do not leave it on for long.

Three settings are about the page itself. They are only in the file or the environment:

| Setting | Type | Default | Description |
|---|---|---|---|
| `Administration:Settings:UseStored` | Yes or no | `true` | `false`: nothing that was saved counts, and the page can only remove it. Needs a restart |
| `ConfigSync:Enabled` | Yes or no | `true` | Whether each node looks for settings that were saved on another node. `false` is only for single-node installations where nobody changes the table by hand |
| `ConfigSync:IntervalSettings:Interval` | Time | `00:00:10` | The time from one look to the next, at least a second |

`UseStored` is the way out when a saved value does harm and nobody can open the page: set `Administration__Settings__UseStored=false`, restart,
reset the value on the page, take the variable away, restart.

## Check that it works

1. Start the application, sign in as `SuperAdmin` and open `/api/administration/app-config` in the browser. `useStored` is `true`, and
   your settings are in `groups`.
2. Save another name of the application on your page. It is there without a restart, and in multi-node installations on all nodes after
   10 seconds.
3. Open `/api/administration/audit`. The first entry is `AppConfigChanged`, with the old and the new name.
4. Restart. The log has a line "Settings that administrators saved win over the file and the environment" with the name of the setting.

| Problem | Reason |
|---|---|
| The answer is 403 | The account has no `SuperAdmin`. Other permissions do not open this page |
| A change in the file has no effect | Somebody saved this setting on the page. Reset it there |
| A saved value has no effect | The code reads it with `IOptions<T>`, or keeps it in a field. Use `IOptionsMonitor<T>.CurrentValue` |
| `ignored` has a sentence | The rules are others than at the time of the save. Save a new value or reset it |
| Only one node has the new value | `ConfigSync:Enabled` is `false` on the others, or they have another database |
| The status page says `UpToDate: false` | The node that answers cannot read the table. It goes on with the values it has |
| The start stops with "cannot be on the app configuration page" | The message names the setting and what to do |

## In detail

- **Where the values are.** In the table `StoredSettings`, one row for each changed setting, as text in the form of a settings file. One
  more row, `Version`, counts the saves.
- **How they get into the application.** `InitializeAdministrationAsync` adds a configuration source behind all others, and the last
  source wins. Code that reads a setting before that call has the value of the file.
- **Multi-node installations.** The node that saved has the values at once. On the others, the job `ConfigSync` looks at the row `Version`
  and reads the rest when it changed. The page always shows what is in the database, whichever node answers.
- **The status page** is about the node that answers: whether saved settings count there, how many, which ones it ignores, and the levels
  of its log now. Those can be others than on the page when code has changed them.
- **Two saves at once.** The number in `Version` goes up in the same transaction as the values and the entry of the audit. Of two saves
  with one number, the second is refused.
- **After an update of the application.** A saved value that breaks a new rule does not count, and the default applies. When a rule
  about several settings is broken, none of the saved values of this class counts. The application starts all the same, the log warns
  once, and the page and the status name the settings. Nothing is deleted: after a step back to the old version, the values count again.
- **What nobody changed stays with the file.** A value that is sent as the page showed it is not saved. So the file goes on deciding.
- **Log levels.** `Microsoft` and `System` follow `Default` until somebody chooses a level for them. A change is in the log as a
  warning, so that it can be seen with every level but `Error` and `Fatal`. A level that code has set with `ILogHelperService` stays
  until somebody saves another level on the page.
- **When the database is away**, all values stay as they are. The log has one warning, and a line when it works again.
- **Code that listens** with `IOptionsMonitor.OnChange` runs on each node after a change. An exception there is an error in the log. The
  settings count all the same.
- **Lengths.** A text has at most 2,000 characters, a full name 200.
