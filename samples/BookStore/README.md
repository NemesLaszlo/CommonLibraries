# BookStore

A small web application that uses all three libraries, with an SQLite file as its database.

```bash
dotnet run
```

Open <http://localhost:5080> and import some books. The page follows a long-running job.

| Look at | For |
|---|---|
| [Program.cs](Program.cs) | The start-up code, step by step |
| [Controllers/BooksController.cs](Controllers/BooksController.cs) | Pages, search, errors, a Razor view as text |
| [Controllers/ImportsController.cs](Controllers/ImportsController.cs), [Jobs/ImportJob.cs](Jobs/ImportJob.cs) | A long-running job |
| [Jobs/CleanupJob.cs](Jobs/CleanupJob.cs) | A scheduled job |
| [appsettings.template.json](appsettings.template.json) | Every setting. Remove one from `appsettings.json` and start again: it comes back |

The commands work too; run them after the first start, or migrate first:

```bash
dotnet run -- database migrations migrate
dotnet run -- database migrations list
dotnet run -- database populate --record-count 1000
```
