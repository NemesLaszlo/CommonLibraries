# API errors

The errors that people got from the API, on a page for administrators: when, where, for whom, and the id that leads to the log. So
an administrator can answer "it says something went wrong" without a look at the server.

![A request fails in a controller and the caller gets the answer at once. Beside that, the error goes into a queue in memory, from which a writer in the background stores it in the database, and the page for administrators reads it there. What is too much or cannot be stored is only counted](diagrams/administration-api-errors.png)

No answer waits for the database. An error that cannot be stored is counted, and the log has all of them anyway.

## Install

The page is a part of **CommonLibraries.Administration**. When the [audit](administration-audit.md#install) is there, the errors are
too: the same package, the same two calls in `Program.cs`, and the table `ApiErrors` in the same migration. Then:

1. Give the people who may read the errors the permission `ErrorAuditReader`. `SuperAdmin` includes it.
2. For errors outside the controllers, such as those of middleware and minimal APIs, use the error handler of ASP.NET Core. Put it
   before everything else:

   ```csharp
   app.UseExceptionHandler(error => error.Run(async context =>
       await context.Response.WriteAsJsonAsync(new { message = "Something went wrong." })));
   ```

   The library only looks on. Your handler answers as before.

## Which errors

| Who sent the request | Stored |
|---|---|
| Somebody who is signed in | Every error, from status 400 |
| A visitor | Only failures of the server, from status 500. Anybody can cause the others, so they would fill the table |

An error is an exception that an action of a controller has thrown, or one that nobody caught. Not stored are:

- an answer that an action builds itself, such as `return NotFound()`. Throw an `AppException` instead
- a request that is refused before it reaches an action: no login, no permission, an address that does not exist
- a request whose caller has left, or that fails after a part of the answer was sent. The log has the second one

## What is stored

| Column | Holds |
|---|---|
| `At`, `Status`, `Method`, `Server` | When, the status of the answer, `GET` or another method, and the name of the server |
| `Code`, `Message` | The error code and the message of the answer. Both are null for an error outside the controllers |
| `ExceptionType` | The class of an exception that nobody expected, such as `System.TimeoutException`. Its text is in the log only |
| `Path` | The path without the query string |
| `AccountId` | The account, or null for a visitor. The name is read from the accounts when somebody opens the page |
| `RequestId` | The id that is in the answer and in every line that the request wrote into the log |

The `details` of an answer, the query, the headers, the cookies and the body are never stored. Three rules for the application keep
the table free of what people type:

- **The message of an error is a fixed text.** What somebody typed belongs into the details:

  ```csharp
  throw new AppException<ErrorCode>(ErrorCode.NotFound, new { isbn }, "There is no such book.", 404);
  ```

- **A credential does not belong into a path.** When it has to be there, as in a link of an email, the name of the route value tells
  it: `/invitations/{token}` is stored as `/invitations/***`. The names are those that also count for the
  [log](errors-and-logging.md#logging).
- **A path has ids, not names.** The name of a person in `/users/ada` would stay here when the account is deleted, until `KeepFor` is over.

## Read them

All below `api/administration/api-errors`, for signed-in users with `ErrorAuditReader`:

| Request | Answer |
|---|---|
| `GET` | A page of errors, the newest first |
| `GET /{id}` | One error, with `message`, `exceptionType`, `server` and `requestId` |
| `GET /export/xlsx` | An Excel file with the same filters, at most 1,000,000 rows. The export is an entry of the audit |
| `GET /export/csv` | A CSV file with the same filters. `separator` is `comma` (the default), `semicolon` or `tab`. It is an entry of the audit too |

| Filter | Finds |
|---|---|
| `search` | A part of the user name or of the path. Upper case does not count |
| `codes` | One of these error codes: `codes=NotFound&codes=Unexpected` |
| `status` | This HTTP status |
| `requestId` | The request with this id, which people read in the error message |
| `accountId`, `server` | The errors of an account, or of a server |
| `from`, `to` | From this moment, and before that one. With an offset, `2026-05-01T00:00:00+02:00`, or in UTC. In an address, `+` is written `%2B` |
| `orderByAsc` | `true` for the oldest first |
| `offset`, `count` | The page: `count` is 1 to 200, and 50 without it |

```json
{
  "id": "019b6c7e-4f0a-7c1e-9b1d-2f6a3c5d7e90",
  "at": "2026-05-01T12:00:00Z",
  "status": 500,
  "code": "Unexpected",
  "method": "POST",
  "path": "/api/orders/10042/pay",
  "accountId": "5f0c6d52-8a34-4a53-9a55-0f3f7d2c1b11",
  "userName": "ada",
  "message": "Something went wrong.",
  "exceptionType": "System.TimeoutException",
  "server": "web-1",
  "requestId": "0HNB2V5QK3M7A:00000003"
}
```

## Settings

| Setting | Type | Default | Description |
|---|---|---|---|
| `Administration:ApiErrors:KeepFor` | Time | `90.00:00:00` | How long an error is kept: 1 to 365 days. The [clean-up](administration-audit.md#settings) deletes older ones. A change needs no restart |
| `Administration:ApiErrors:MaxPerMinute` | Number | `60` | The most errors that a server stores in a minute: 1 to 10000. One account gets a third of it. Needs a restart |
| `Administration:ServerName` | Text | the name of the computer | The name of this server in its errors. Needs a restart |

As an environment variable: `Administration__ApiErrors__MaxPerMinute=300`.

## Check that it works

1. Sign in as an administrator, and open `/api/administration/api-errors/00000000-0000-0000-0000-000000000000` in the browser. The answer
   is an error, because there is no error with this id.
2. Open `/api/administration/api-errors`. The first one has the status 404 and the path of step 1.
3. Search the log for its `requestId`.

| Problem | Reason |
|---|---|
| The answer is 403 | The account has no `ErrorAuditReader` |
| Errors of a minimal API are missing | There is no `UseExceptionHandler`, or it comes after the step that failed |
| Errors of an action are missing | The action builds the answer itself, or the caller is a visitor and the status is below 500 |
| The log warns "errors of the API are not on the page of the administrators" | The line says why: too many in a minute, or the database did not take them |

## In detail

- **A flood** costs next to nothing. The limits are asked first, so an error that comes a thousand times in a minute is stored 60
  times, or 20 times for one account, and the rest is a number. Once a minute, one warning in the log has this number.
- **When the database is away or slow**, the answers do not notice. At most 1,000 errors wait in memory. After a failure the writer
  waits 5 seconds and then tries it with the next ones. The errors of a failed try are lost for this page, and are in the log.
- **At a normal stop** the writer stores what is left, for 5 seconds at most. After a crash, the errors that were still in memory are
  missing here.
- **In multi-node installations**, all nodes store into the same table, and each has limits of its own.
- **Your own handlers** for exceptions (`AddExceptionHandler`) run after that of the library, wherever you register them.
- **The status outside the controllers** is that of the `AppException` or of the `BadHttpRequestException`, for example 413 for a body
  that is too large, and otherwise 500. The library does not know what your handler answers then.
- **Lengths.** A message and a path are cut after 500 characters, the class of an exception after 200. Line breaks are written as
  `%0D%0A`.
- **A URL in a message** loses its password and the values of parameters that are credentials, as in the log. A password in free text
  cannot be recognized.
- **The export** works as that of the [audit](administration-audit.md#in-detail).
