# Errors and logging

## Errors

Give your errors a code, and throw them where they happen:

```csharp
public enum ErrorCode { Unexpected, InvalidInput, NotFound }

throw new AppException<ErrorCode>(ErrorCode.NotFound, "There is no such book.", 404);
throw new AppException<ErrorCode>(ErrorCode.InvalidInput, new { Field = "isbn" }, "The ISBN is not valid.", 400);
```

The caller gets the status code and this body, written with the JSON options of your controllers:

```json
{ "requestId": "0HNR16ML5PMRK:00000001", "error": "NotFound", "message": "There is no such book.", "details": null }
```

The error is a number unless your JSON options write enums as text:
`AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))`.

The filters that do it:

```csharp
builder.Services.Common().AddMvcFilters(filters => filters
    .SetUnhandledExceptionHandler(exception => new AppException<ErrorCode>(ErrorCode.Unexpected, "Something went wrong."))
    .SetInvalidInputHandler((context, state) => new AppException<ErrorCode>(ErrorCode.InvalidInput,
        state.Where(s => s.Value!.Errors.Count > 0).Select(s => s.Key), "Invalid input.", 400)));
```

- An exception that is not an `AppException` goes through the first handler. The exception itself is in the log, so do not
  put its message into the response. Without this handler, the exception goes on to ASP.NET Core.
- The second handler is for input that does not pass its validation attributes. For controllers with `[ApiController]`,
  ASP.NET Core answers those requests first; turn that off with
  `Configure<ApiBehaviorOptions>(o => o.SuppressModelStateInvalidFilter = true)`.
- `SetSystemFilters` chooses which filters run: `ProducesJson`, `ExceptionHandling` and `InputValidation`. With the first
  one, an action that returns a `string` sends it as JSON. `AddExtraFilter` puts your own filters among them.
- Errors below 500 are logged as warnings, others as errors with their stack trace. A caller that closes the connection is
  not an error.

`[PlainText]` on a property refuses control characters, which nobody can see. PostgreSQL stores no text with the character zero, and a
line break in a title can add a header to an email. A text of several lines needs `[PlainText(AllowLines = true)]`.

```csharp
using CommonLibraries.Core.Validation;

public record NewPost([property: PlainText, StringLength(100)] string Title, [property: PlainText(AllowLines = true)] string Text);
```

The filters are for controllers. Minimal APIs and middleware need `UseExceptionHandler`.

`ExceptionsDTO.From(exception)` turns an exception and its inner exceptions into JSON. It holds stack traces, so use it for
your own eyes only.

## Logging

```csharp
builder.Common().ConfigureStandardLogging();
```

This sets up [Serilog](https://serilog.net/) from the section `Serilog`, or logs to the console when the section names no
target:

```json
"Serilog": {
  "MinimumLevel": { "Default": "Information", "Override": { "Microsoft": "Warning" } },
  "WriteTo": [ { "Name": "File", "Args": {
    "path": "logs/app.log", "rollingInterval": "Day",
    "outputTemplate": "{Timestamp:HH:mm:ss} {Level:u3} {RequestId} {Message:lj}{NewLine}{Exception}" } } ]
}
```

Every line of a request has its id in the property `RequestId`. Lines of a job have the id or the name of the job there.

**Credentials.** The values of query parameters and headers are written as `***` when the name tells that they are
credentials:

- it contains `token`, `secret`, `auth`, `key`, `password`, `passwd`, `passcode`, `passphrase`, `pwd`, `session`, `sessid`,
  `cookie`, `jwt`, `saml`, `assertion`, `signature` or `credential`
- or one of its words is `code`, `sig`, `otp`, `totp`, `pin`, `pass`, `ticket` or `sid`, as in `reset_code`
- or it is `state`

This covers the URLs in the values of a log line (`"Calling {Url}", url`), also in lists and logged objects, in lines of
ASP.NET Core itself, in the header `Referer` and inside another parameter. The password in `https://user:password@host` is
hidden too. Headers are logged at the level Debug only.

Line breaks and other control characters except tabs are encoded in the URL, the headers and the method of a request: a
carriage return is written as `%0D`.

Not recognised are a credential in the path of a URL or in free text, and everything that is not a value: an interpolated
message (`$"Calling {url}"`) and the text of an exception.

`RequestUrlRedactor` and `RequestHeaderRedactor` do the same for your own log lines.

**The same message with every request.** While a cache is away, each request could log the same warning. `LogLimit` lets it through
once in a while:

```csharp
using CommonLibraries.Core.Helpers;

private readonly LogLimit _warning = new(TimeSpan.FromMinutes(1), TimeProvider.System); // in a singleton

if (_warning.MayWrite())
    log.LogWarning(ex, "The cache does not answer");
```

**Levels at run time.** `ILogHelperService` changes the lowest level without a restart, for the application, for
`Microsoft` or for `System`. The last two start with the level of the application when they have none of their own:

```csharp
using CommonLibraries.AspNetCore.Services.LogHelperService;
using Serilog.Events;

logHelper.SetCurrentMinLevel(LogChannel.Default, LogEventLevel.Debug);
logHelper.RevertToInitialConfig();
```
