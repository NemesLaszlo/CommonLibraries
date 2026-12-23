using System.Text.Json.Serialization;
using BookStore;
using BookStore.Database;
using BookStore.Jobs;
using CommonLibraries;
using CommonLibraries.AspNetCore.Cache;
using CommonLibraries.AspNetCore.Cli;
using CommonLibraries.AspNetCore.Services.AppSettingsPatch;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

// "BookStore database migrations list" and the like; without a command the application starts.
var command = CliHelper.Parse(args, options => options.AddDatabaseCliOptions<DbType>((database, services) =>
{
    if (database.ConnectionString == null)
        return services.CreateScope().ServiceProvider.GetRequiredService<BookStoreDbContext>();
    var builder = new DbContextOptionsBuilder<BookStoreDbContext>().UseSqlite(database.ConnectionString);
    return new BookStoreDbContext(builder.Options);
}));
if (command.Result == CliParseResultType.CliError)
    return 1;

var builder = WebApplication.CreateBuilder(args);

// 1. The host: settings first, because everything else reads them.
builder.Common().ConfigureAppSettingsPatch();
builder.Common().ConfigureStandardLogging();
builder.Common().ConfigureListenUrls();

// 2. The services.
builder.Services.AddDbContext<BookStoreDbContext>(options => options.UseSqlite(builder.Configuration.GetConnectionString("Books")));
builder.Services.AddControllersWithViews()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
// The filter below answers invalid input, in the same form as every other error.
builder.Services.Configure<ApiBehaviorOptions>(options => options.SuppressModelStateInvalidFilter = true);
builder.Services.Common().AddBaseServices();
builder.Services.Common().AddMvcFilters(filters => filters
    .SetUnhandledExceptionHandler(_ => new AppException<ErrorCode>(ErrorCode.Unexpected, "Something went wrong."))
    .SetInvalidInputHandler((_, state) => new AppException<ErrorCode>(ErrorCode.InvalidInput,
        state.Where(s => s.Value!.Errors.Count > 0).ToDictionary(s => s.Key, s => s.Value!.Errors.Select(e => e.ErrorMessage)),
        "The input is not valid.", StatusCodes.Status400BadRequest)));
builder.Services.Common().AddSecurityHeaders(builder.Configuration);
builder.Services.Common().AddCors(cors => cors.SetDefault(builder.Configuration));
builder.Services.Common().AddFrontend();
builder.Services.Common().Cache.AddCache(builder.Configuration);
builder.Services.Common().AddLongPollingJobs<ErrorCode, BookStoreDbContext>(jobs =>
    jobs.CacheOptions = CacheOptions.WithAbsoluteExpirationRelativeToNow(TimeSpan.FromMinutes(10)));
builder.Services.Configure<CleanupJobSettings>(builder.Configuration.GetSection("Jobs:Cleanup"));
builder.Services.Common().AddHostedJob<CleanupJob, CleanupJobSettings>();

var app = builder.Build();
app.Services.GetRequiredService<IAppSettingsPatchService>().LogEntries(app.Logger);
if (command.CliAction != null)
    return await command.CliAction(app.Services);

// 3. The middleware, and what has to be ready before the first request.
app.Common().UseSecurityHeaders();
app.Common().UseFrontend();
app.UseRouting();
app.Common().UseCors();
app.MapControllers();

await using (var scope = app.Services.CreateAsyncScope())
{
    // Several servers may do this at the same time: one migrates, the others wait.
    await scope.ServiceProvider.GetRequiredService<BookStoreDbContext>().Database.MigrateWithLockAsync(app.Logger);
    await scope.ServiceProvider.GetRequiredService<ICache>().InitializeAsync();
}
app.Common().InitializeHostedJobs();
await app.RunAsync();
return 0;
