# Getting started

## Add the submodule

```bash
git submodule add https://github.com/NemesLaszlo/CommonLibraries.git submodules/CommonLibraries
dotnet sln add --include-references false submodules/CommonLibraries/CommonLibraries.Core submodules/CommonLibraries/CommonLibraries.AspNetCore
dotnet add YOUR_PROJECT reference submodules/CommonLibraries/CommonLibraries.AspNetCore
```

For Redis or a database cache, add and reference `CommonLibraries.Caching` the same way.

- Your project needs a folder of its own. If its `.csproj` is in the root of the repository, it also compiles the files of
  the submodule and fails.
- The submodule has its own `Directory.Build.props`, `Directory.Build.targets` and `Directory.Packages.props`, so yours do
  not change how it builds.
- Your application needs at least the version of EF Core that the libraries use; an older one fails at the restore.
- With several SDKs on a machine, a [`global.json`](https://learn.microsoft.com/dotnet/core/tools/global-json) in your
  repository keeps it on .NET 10.

Someone who clones your repository needs the submodule too: `git clone --recurse-submodules`, or
`git submodule update --init` afterwards. In GitHub Actions, set `submodules: true` on `actions/checkout`.

To move to a release:

```bash
git -C submodules/CommonLibraries fetch --tags
git -C submodules/CommonLibraries checkout v1.0.2
git add submodules/CommonLibraries
```

## The three steps of a start

Every feature is a method on one of three objects. `Common()` gives access to them:

| Step | Object | For |
|---|---|---|
| 1 | `builder.Common()` | The host: `appsettings.json`, logging, URLs |
| 2 | `builder.Services.Common()` | Services, filters, jobs, cache |
| 3 | `app.Common()` | Middleware, and the start of the jobs |

Nothing is on by itself. An application calls what it needs:

```csharp
using CommonLibraries;

var builder = WebApplication.CreateBuilder(args);

// 1. The host. The update of the settings goes first, because everything else reads them. It needs an appsettings.template.json.
builder.Common().ConfigureAppSettingsPatch();
builder.Common().ConfigureStandardLogging();
builder.Common().ConfigureListenUrls();

// 2. The services.
builder.Services.AddControllers();
builder.Services.Common().AddBaseServices();
builder.Services.Common().AddMvcFilters(filters => filters
    .SetUnhandledExceptionHandler(_ => new AppException<ErrorCode>(ErrorCode.Unexpected, "Something went wrong.")));
builder.Services.Common().AddSecurityHeaders(builder.Configuration);
builder.Services.Common().AddCors(cors => cors.SetDefault(builder.Configuration));
builder.Services.Common().AddFrontend(); // wwwroot/Frontend must exist; without a frontend, remove this and UseFrontend

var app = builder.Build();

// 3. The middleware, in this order.
app.Common().UseSecurityHeaders();
app.Common().UseFrontend();
app.UseRouting();
app.Common().UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Common().InitializeHostedJobs(); // with AddHostedJob
app.Run();
```

The whole of it, with a database and jobs, is in [samples/BookStore/Program.cs](../samples/BookStore/Program.cs).

Start-up code and extension methods need `using CommonLibraries;` only. Other types are in the namespace of their folder; the
samples in the guides show it.

## Base services

`AddBaseServices` registers what other features use, and what you may use too:

- `IRequestIdService`: the id that connects a response with its log lines.
- `IViewRenderService`: renders a Razor view to text, for example for an e-mail. It needs `AddControllersWithViews`;
  an application without views can leave that out.
- `ILifeTimeEvents`: actions for when the application has started, begins to stop, and has stopped.

```csharp
using CommonLibraries.AspNetCore.Services.LifeTimeEvents;
using CommonLibraries.AspNetCore.Services.ViewRender;

app.Services.GetRequiredService<ILifeTimeEvents>().OnStopped = services => { /* the last thing to do */ };
var html = await views.RenderView("~/Views/Mail/Welcome.cshtml", model, bag => bag.Title = "Welcome");
```
