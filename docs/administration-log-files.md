# Log files

The log of the application, on a page for administrators: read a file, find everything that one request wrote, or download the files.
Nobody needs a login on the server for it.

![Two servers write their log files into one shared folder. The page for administrators asks one of them, which shows the files of both. A search takes the time of a request from the API errors and reads only the files around it. The audit gets one entry for each reader, file and hour](diagrams/administration-log-files.png)

The [audit](administration-audit.md) says who read what: one entry for each reader, file and hour, and one for every search and every
download. When the entry cannot be saved, there is no answer.

## Install

The page is a part of **CommonLibraries.Administration**. [Serilog](https://serilog.net) writes the files, from the same place in
`appsettings.json` that sets up the rest of the log. When the [audit](administration-audit.md#install) is there, three things are left:

1. Log with the setup of the library, in `Program.cs`:

   ```csharp
   builder.Common().ConfigureStandardLogging();
   ```
2. Add the entry `File` to `Serilog:WriteTo` in `appsettings.json`, after the one for the console:

   ```json
   "Serilog": {
     "WriteTo": [
       { "Name": "Console" },
       {
         "Name": "File",
         "Args": {
           "path": "/var/log/shop/Shop-%SERVER_NAME%-.log",
           "formatter": "CommonLibraries.Administration.Services.LogFiles.LogLineFormat, CommonLibraries.Administration",
           "rollingInterval": "Day",
           "rollOnFileSizeLimit": true,
           "fileSizeLimitBytes": 52428800,
           "retainedFileCountLimit": 30,
           "retainedFileTimeLimit": "14.00:00:00"
         }
       }
     ]
   }
   ```

   [Settings](#settings) explains each line. Change the folder and the name `Shop`. The application makes the folder when it is missing.
3. Give the people who may read the log the permission `LogFilesReader`. `SuperAdmin` includes it. Read
   [what they see](#what-an-administrator-sees) first.

**In a container**, the folder has to be a volume, or the files are gone with the container. The rest of the disk can be read-only. Where
the platform collects the console anyway, leave the entry `File` out. The page is then empty.

**In multi-node installations**, give all nodes the same shared folder. Each server writes files of its own there, and whichever answers
shows all of them. Without a shared folder, each server shows only its own files, and the page says which server answered. Every server
needs a name of its own, in `Administration:ServerName` or from its host name.

**A command that runs beside the application**, such as `database migrations migrate`, writes files of its own: the name of its server ends
with `-command`, for example `Shop-web-1-command-20260501.log`. For that, `CliHelper.Parse` has to run before the application is built, as
the [guide for commands](database.md#commands) shows it. A command that you start in another way needs a name of its own in
`Administration:ServerName`.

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

While a server runs, there is also an empty file `Shop-web-1.lock`. It keeps the name of the server for one process. After a crash it
stays, and the clean-up deletes it when no log file of this server is left.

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

All in `Args` of the entry `File`. These are settings of Serilog, and its defaults count where one is missing:

| Setting | Type | Without it | Description |
|---|---|---|---|
| `path` | Text | no files | The folder and the name. `%SERVER_NAME%` becomes the name of the server, and other environment variables work in the same way. Serilog puts the day in front of the ending |
| `formatter` | Text | another form of the lines | The class that writes the lines. The page needs the one above to search |
| `rollingInterval` | Choice | `Infinite` | When a new file begins: `Infinite` for never, `Year`, `Month`, `Day`, `Hour` or `Minute` |
| `fileSizeLimitBytes` | Number | 1 GB | How large a file may get, in bytes |
| `rollOnFileSizeLimit` | Yes or no | `false` | `true`: another file begins at this size. `false`: nothing more is written until the next day |
| `retainedFileCountLimit` | Number | `31` | The most files of one server. The oldest go first |
| `retainedFileTimeLimit` | Time | no limit | How long a file is kept. Also counts for the files of servers that are gone |

And one of the administration:

| Setting | Type | Default | Description |
|---|---|---|---|
| `Administration:ServerName` | Text | the name of the computer | The name of this server in `%SERVER_NAME%`. Characters that a file name cannot have become `_` |

All need a restart. 30 files of 50 MB are at most 1.5 GB for each server. As an environment variable, when the entry is the second one:
`Serilog__WriteTo__1__Args__path=/var/log/shop/Shop-%SERVER_NAME%-.log`.

- **Give each application a folder of its own.** Whoever may read the log files of one can read all files there that have the same form of
  name.
- **A relative path** starts at the folder in which the application was started. For a Windows service that is the system folder of
  Windows, so write the full path there.
- **Old files go by themselves.** Each server deletes its own when it begins a new one. Those of servers that are gone, such as containers
  from before an update, are deleted by the job `Administration clean-up`, once a day on every node. They go after
  `retainedFileTimeLimit`, counted from their last line, and never within two days. Without this limit, or when the job is switched off in
  [`Administration:CleanUp`](administration-audit.md#settings), they stay until somebody deletes them.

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
| `reason` is `NotConfigured` | `Serilog:WriteTo` has no entry `File` with a `path` |
| The status page says `OwnServerName: false` | Another process with this name writes into the same folder. Give each a name of its own in `Administration:ServerName` |
| The status page says `Searchable: false` | The entry `File` has another `formatter`, or an `outputTemplate` |
| `reason` is `NoStandardLogging` | The application does not call `ConfigureStandardLogging()` |
| A file that was there is "not found" | Another server answered. The `details` name both. Share the folder |
| Files are in the folder but not on the page | Their names have another form than `path` and `rollingInterval` say now, for example from before a change |
| Old files of other servers stay | The name of a file has no time (`rollingInterval` is `Infinite`), `retainedFileTimeLimit` is missing, or the application may not delete them. A warning in the log then says so |
| The search finds nothing | `serverNotHere` names another server, or `searchedBackTo` says that the time was over: give `at` |

## In detail

- **The entry** is the first one in `Serilog:WriteTo` with the name `File`, at any place in the list. The page takes the folder and the
  form of the names from it. A target inside another one, such as `Async`, is not found.
- **A disk that is full later**, or a folder that is gone, does not stop the application. The entries are missing in the file and the
  console has them. Nothing counts them.
- **Two processes with one server name** cannot share a file, for example two containers with the same name and folder. On Linux they write
  over each other, and lines of both can be lost. On Windows the second one gets a file of its own, `_001`. The second one warns in its log
  at the start, and the status page says so. On a network share without locks for files, there is no warning.
- **Files in another form**, such as those of an `outputTemplate` or in JSON, are listed, shown and downloaded, with credentials in
  addresses as `***`. A search finds nothing in them. The filter `to` leaves out only files that begin after this time, and the page cannot
  tell when these begin, so it lists them.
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
