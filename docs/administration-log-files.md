# Log files

The log of the application, on a page for administrators: read a file, find everything that one request wrote, or download the files.
Nobody needs a login on the server for it.

![Two servers write their log files into one shared folder. The page for administrators asks one of them, which shows the files of both. A search takes the time of a request from the API errors and reads only the files around it. The audit gets one entry for each reader, file and hour](diagrams/administration-log-files.png)

The [audit](administration-audit.md) says who read what: one entry for each reader, file and hour, and one for every search and every
download. When the entry cannot be saved, there is no answer.

## Install

The page is a part of **CommonLibraries.Administration**. When the [audit](administration-audit.md#install) is there, two things are left:

1. Log with the setup of the library, and give `AddAdministration` a folder. The application makes it when it is missing. A relative
   folder is below the application:

   ```csharp
   builder.Common().ConfigureStandardLogging();
   builder.Services.Common().AddAdministration<ErrorCode, AppDb>(builder.Configuration, "logs", error => ...);
   ```

   A command that runs beside the application, such as one for the database, gives `null` instead of a folder. It then writes no log
   file, whatever the settings say.
2. Give the people who may read the log the permission `LogFilesReader`. `SuperAdmin` includes it. Read
   [what they see](#what-an-administrator-sees) first.

The console and the targets in `Serilog:WriteTo` stay as they are.

**In a container**, the folder has to be a volume, or the files are gone with the container. The rest of the disk can be read-only. Where
the platform collects the console anyway, turn the files off with `Administration:LogFiles:Enabled`.

**In multi-node installations**, give all nodes the same shared folder. Each server writes files of its own there, and whichever answers shows
all of them. Without a shared folder, each server shows only its own files, and the page says which server answered. Every server needs
a name of its own, in `Administration:ServerName` or from its host name. On a network share, two computers with the same name may write
over each other in one file.

## What an administrator sees

Everything that the application logs. That can be names, email addresses, IP addresses and what people did, so give the permission only to
those who may know it.

| In the log | What the page shows |
|---|---|
| The value of a parameter of a URL whose name tells that it is a credential, such as `token`, `password` or `code` | `***` |
| The password in `https://user:password@host` | `***` |
| The same in the text of an exception, or in a message that was put together by hand | `***`. The console shows it |
| A credential in the path of a URL, in a connection string or in free text | **All of it.** Nothing can recognize it, so do not log it |
| Headers and other details of a request | Only at the level `Debug`, with credentials as `***`. So do not leave `Debug` on for long |

The [list of names](errors-and-logging.md#logging) that count as credentials can grow with a new version of the library. The page, the
search and the download hide the values once more when somebody reads, so this also covers files that an older version wrote. The file on
the disk stays as it was written: whoever may open the folder sees that.

Nobody can change or delete a file on the page.

## The files

| | |
|---|---|
| Name | `Shop-web-1-20260501.log`: the application, the server and the day. A second file of the same day ends with `_001.log` |
| Entry | `2026-05-01 12:00:00.123 INF [0HNB2V5QK3M7A:00000003] Order 10042 is paid` |
| Time | In UTC. Only the day in the name is that of the server's time zone |
| Level | `VRB`, `DBG`, `INF`, `WRN`, `ERR` or `FTL`, from the least to the most important |
| In the brackets | The id of the request, the name of a job, or nothing |
| Further lines | Start with two spaces. So a line that starts with a time is always a new entry, and nobody can fake one with a line break in a name |

Beside them is a small file `Shop-web-1.lock` for each server. It stays empty. Two processes of one server take turns with it.

## Read them

All below `api/administration/log-files`, for signed-in users with `LogFilesReader`:

| Request | Answer |
|---|---|
| `GET` | A page of the files, the one that was written last first. `server`, `from` and `to` find those with lines of a server and a time. `offset` and `count` choose the page: `count` is 1 to 200, and 50 without it |
| `GET /{name}` | The end of a file, at most 512 KB. `before={start}` gives the part in front of it, until `start` is 0 |
| `GET /search?requestId=` | All entries of a request. `at` is the time when it ended, as closely as you know it |
| `GET /download?names=&names=` | These files in a ZIP file, at most 100. Instead of names: `server`, `from` and `to` |

```json
{ "answeredBy": "web-1", "enabled": true, "reason": null, "offset": 0, "count": 50, "totalItemCount": 1,
  "items": [ { "name": "Shop-web-1-20260501.log", "server": "web-1", "size": 48213, "modified": "2026-05-01T12:00:00Z" } ] }
```

The answer of a search:

| Field | Holds |
|---|---|
| `entries` | The entries with `at`, `level` and `text`, the oldest first. The text has the exception too |
| `files` | The names of the files that were read |
| `cut` | True when there are more than 2,000 entries, or one is longer than 8,000 characters |
| `searchedBackTo` | Null, or the moment up to which the search came in its 20 seconds. What is older was not searched |
| `serverNotHere` | Null, or the server that answered the request, when none of its files is here |

| Kind in the audit | When |
|---|---|
| `LogFileViewed` | Somebody read a file. All parts of a file within an hour are one entry |
| `LogFilesSearched` | Somebody searched, with the id of the request |
| `LogFilesDownloaded` | Somebody downloaded files, with their names or the filter |

## Settings

| Setting | Type | Default | Description |
|---|---|---|---|
| `Administration:LogFiles:Enabled` | Yes or no | `true` | `false` writes no files. Those that are there can still be read |
| `Administration:LogFiles:Folder` | Text | the folder in `AddAdministration` | Where the files are |
| `Administration:LogFiles:KeepFor` | Time | `14.00:00:00` | How long a file is kept: 1 day to 10 years |
| `Administration:LogFiles:MaxFileSize` | Size | `50mb` | The day gets another file above it |
| `Administration:LogFiles:MaxFiles` | Number | `30` | The most files of one server. The oldest go first |
| `Administration:ServerName` | Text | the name of the computer | The name of this server in its files |

All need a restart. 30 files of 50 MB are at most 1.5 GB for each server. As an environment variable:
`Administration__LogFiles__Folder=/var/log/shop`.

What is logged at all is the matter of `Serilog:MinimumLevel`, as for the console. Administrators change it on the
[app configuration page](administration-app-configuration.md).

## Check that it works

1. Start the application, sign in as an administrator and open `/api/administration/log-files` in the browser. `enabled` is `true`, and
   there is a file of today.
2. Open `/api/administration/log-files/` with its name behind. The text begins with the start of the application.
3. Open `/api/administration/log-files/x`. The answer is an error with a `requestId`. Open
   `/api/administration/log-files/search?requestId=` with this id behind: the entry of the error is there.

| Problem | Reason |
|---|---|
| The answer is 403 | The account has no `LogFilesReader` |
| `reason` is `CannotWrite` | The application may not write into the folder. A warning at the start says why. The application runs without log files |
| The status page says `TakesTurns: false` | The folder has no locks for files, or the `.lock` file there belongs to another account: delete it and restart. The log is written, but two processes with one server name would lose lines |
| `reason` is `NoStandardLogging` | The application does not call `ConfigureStandardLogging()` |
| `reason` is `NoFolder` or `SwitchedOff` | `AddAdministration` got `null`, or `Enabled` is `false` |
| A file that was there is "not found" | Another server answered. The `details` name both. Share the folder |
| The search finds nothing | `serverNotHere` names another server, or `searchedBackTo` says that the time was over: give `at` |

## In detail

- **The first line** is written when the logger is made, before the rest of the application starts. So a start that fails is in the file.
- **A disk that is full later**, or a folder that is gone, does not stop the application. The entries are missing in the file, the console
  has them, and the status page counts them. The application tries again a minute later.
- **Two processes of one computer** with the same server name, such as the old and the new one of a restart, or two containers that share
  the folder, take turns in one file and lose no line. The one that writes has a lock on the `.lock` file. When it hangs, the other waits for 2
  seconds, once, and goes on without its lines. When it ends, in whatever way, the system takes the lock away.
- **A name from a request** is only compared with the names in the folder. A path, `..`, a link, and a file that is no log file of this
  application are not found.
- **Files of today** can be read while they are written. Reading never keeps the server from writing or deleting a file.
- **A long line.** A part of a file starts at a line. When a line is longer than 512 KB, the part starts behind a space in it, and `cut` is
  `true`.
- **Which files a search reads.** With a time, the file that was written then and the next one, of each server. The time comes from `at`, or
  from the [API error](administration-api-errors.md) with this id, which also tells the server. Without a time, the newest files come
  first, until the request is found. What a request wrote more than five minutes before it ended can be missing; the file has it.
- **A job** is found by the text in its brackets: `requestId=HostedJob 'CleanUp'`.
- **A download** is sent while the files are read, so its size does not matter to the server. When reading fails, the connection ends before
  the file does, and the browser reports a failed download. A file that is deleted in the meantime is left out.
- **Control characters** are written as in a URL, `%1B` for example, so they do nothing in a terminal.
- **Line breaks inside an entry** count in all forms, also those of Unicode.
