using CommandLine;
using CommonLibraries.AspNetCore.DatabaseCli;

namespace CommonLibraries.AspNetCore.Cli;

/// <summary>The commands of an application.</summary>
public class ParseArgumentsOptions
{
    internal Dictionary<Type, ICliHandler> RootHandlers { get; } = new() { [typeof(RunVerb)] = new RunHandler() };

    internal Parser Parser { get; private set; } = new(settings =>
    {
        // Arguments such as --urls belong to ASP.NET Core.
        settings.IgnoreUnknownArguments = true;
        settings.CaseSensitive = false;
        settings.CaseInsensitiveEnumValues = true;
        settings.AutoHelp = true;
        settings.HelpWriter = Parser.Default.Settings.HelpWriter;
    });

    internal bool ToolHook { get; private set; }

    /// <summary>Adds a command.</summary>
    public ParseArgumentsOptions RegisterRootHandler<T>(ICliHandler<T> handler) where T : class
    {
        RootHandlers[typeof(T)] = handler;
        return this;
    }

    /// <summary>Uses another parser.</summary>
    public ParseArgumentsOptions UseParser(Parser parser)
    {
        Parser = parser;
        return this;
    }

    /// <summary>Recognises tools that load the application, such as NSwag, with <see cref="CliParseResultType.Tool"/>.</summary>
    public ParseArgumentsOptions UseToolHook()
    {
        ToolHook = true;
        return this;
    }

    /// <summary>Adds the command <c>database</c>: migrations, copy, clear, and random data.</summary>
    /// <typeparam name="TDbType">The database engines the application supports.</typeparam>
    /// <param name="getDbContext">
    /// Creates the context for a database. Null values mean the application's own database. The command disposes the context.
    /// </param>
    public ParseArgumentsOptions AddDatabaseCliOptions<TDbType>(Func<DbInfo<TDbType>, IServiceProvider, AppDbContext> getDbContext)
        where TDbType : struct, Enum =>
        RegisterRootHandler(new DatabaseHandler<TDbType>(getDbContext));

    private sealed class RunHandler : ICliHandler<RunVerb>
    {
        public CliParseResult Run(ParseArgumentsOptions options, string[] args, object? verb) => new(CliParseResultType.Run);
    }
}
