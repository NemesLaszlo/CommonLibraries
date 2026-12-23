using CommonLibraries.AspNetCore.Cli;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.AspNetCore.DatabaseCli;

internal sealed class DatabaseHandler<TDbType>(Func<DbInfo<TDbType>, IServiceProvider, AppDbContext> getDbContext)
    : CliVerbHandler<DatabaseVerb> where TDbType : struct, Enum
{
    protected override void RegisterHandlers(ParseArgumentsOptions options, IVerbCliHandlerBuilder builder)
    {
        builder.RegisterHandler(new CopyHandler<TDbType>(getDbContext));
        builder.RegisterHandler(new ClearHandler<TDbType>(getDbContext));
        builder.RegisterHandler(new PopulateHandler<TDbType>(getDbContext));
        builder.RegisterHandler(new MigrationsHandler<TDbType>(getDbContext));
    }
}

internal sealed class MigrationsHandler<TDbType>(Func<DbInfo<TDbType>, IServiceProvider, AppDbContext> getDbContext)
    : CliVerbHandler<MigrationsVerb> where TDbType : struct, Enum
{
    protected override void RegisterHandlers(ParseArgumentsOptions options, IVerbCliHandlerBuilder builder)
    {
        builder.RegisterHandler(new ListHandler<TDbType>(getDbContext));
        builder.RegisterHandler(new MigrateHandler<TDbType>(getDbContext));
        builder.RegisterHandler(new ScriptHandler<TDbType>(getDbContext));
    }
}

internal sealed class ListHandler<TDbType>(Func<DbInfo<TDbType>, IServiceProvider, AppDbContext> getDbContext)
    : CliActionHandler<ListVerb<TDbType>> where TDbType : struct, Enum
{
    protected override async Task Run(IServiceProvider services, ListVerb<TDbType> args)
    {
        await using var context = getDbContext(args.Info, services);
        var applied = (await context.Database.GetAppliedMigrationsAsync()).ToHashSet();
        foreach (var migration in context.Database.GetMigrations())
            Console.WriteLine($"Name: '{migration}', applied: {(applied.Contains(migration) ? "yes" : "no")}");
    }
}

internal sealed class MigrateHandler<TDbType>(Func<DbInfo<TDbType>, IServiceProvider, AppDbContext> getDbContext)
    : CliActionHandler<MigrateVerb<TDbType>> where TDbType : struct, Enum
{
    protected override async Task Run(IServiceProvider services, MigrateVerb<TDbType> args)
    {
        await using var context = getDbContext(args.Info, services);
        await context.Database.MigrateWithLockAsync(args.MigrationName, services.GetRequiredService<ILogger<MigrateHandler<TDbType>>>());
    }
}

internal sealed class ScriptHandler<TDbType>(Func<DbInfo<TDbType>, IServiceProvider, AppDbContext> getDbContext)
    : CliActionHandler<ScriptVerb> where TDbType : struct, Enum
{
    protected override async Task Run(IServiceProvider services, ScriptVerb args)
    {
        await using var context = getDbContext(new DbInfo<TDbType>(null, null, null), services);
        var script = context.Database.MigrateGenerateScript(args.LastAppliedMigration, args.TargetMigration, args.ScriptType);
        Console.WriteLine(string.IsNullOrEmpty(script) ? "[No script is required to reach the target migration]" : script);
    }
}

internal sealed class ClearHandler<TDbType>(Func<DbInfo<TDbType>, IServiceProvider, AppDbContext> getDbContext)
    : CliActionHandler<ClearVerb<TDbType>> where TDbType : struct, Enum
{
    protected override async Task Run(IServiceProvider services, ClearVerb<TDbType> args)
    {
        await using var database = new ManagedDatabase(getDbContext(args.Info, services), "the database",
            services.GetRequiredService<ILogger<ClearHandler<TDbType>>>());
        database.CheckClear(args);
        await database.UpdateAsync(args);
        await database.ClearAsync();
    }
}

internal sealed class PopulateHandler<TDbType>(Func<DbInfo<TDbType>, IServiceProvider, AppDbContext> getDbContext)
    : CliActionHandler<PopulateVerb<TDbType>> where TDbType : struct, Enum
{
    protected override async Task Run(IServiceProvider services, PopulateVerb<TDbType> args)
    {
        await using var context = getDbContext(args.Info, services);
        await context.Populate(args.RecordCount, args.UniqueCount, services.GetRequiredService<ILogger<PopulateHandler<TDbType>>>());
    }
}

internal sealed class CopyHandler<TDbType>(Func<DbInfo<TDbType>, IServiceProvider, AppDbContext> getDbContext)
    : CliActionHandler<CopyVerb<TDbType>> where TDbType : struct, Enum
{
    protected override async Task Run(IServiceProvider services, CopyVerb<TDbType> args)
    {
        var log = services.GetRequiredService<ILogger<CopyHandler<TDbType>>>();
        await using var source = new ManagedDatabase(getDbContext(args.From, services), "the source", log);
        await using var target = new ManagedDatabase(getDbContext(args.To, services), "the target", log);
        if (await source.IsSameAsync(target))
            throw new InvalidOperationException("The source and the target are the same database.");
        // Everything that can go wrong is checked before the target loses its data.
        target.CheckCopy();
        target.CheckClear(args);
        await source.UpdateAsync(args);
        try
        {
            await source.CheckRowsAsync(target);
            await target.UpdateAsync(args);
            await target.ClearAsync();
            await source.CopyToAsync(target);
        }
        finally
        {
            await source.RestoreVersionAsync();
        }
        log.LogInformation("All tables have been copied");
    }
}
