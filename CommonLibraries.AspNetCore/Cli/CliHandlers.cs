using System.Reflection;
using CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.AspNetCore.Cli;

/// <summary>Handles one word of the command line.</summary>
public interface ICliHandler
{
    /// <summary>Handles the rest of the command line.</summary>
    /// <param name="options">All commands and the parser.</param>
    /// <param name="args">The arguments after the words that were handled already.</param>
    /// <param name="verb">The options object of this word.</param>
    CliParseResult Run(ParseArgumentsOptions options, string[] args, object? verb);
}

/// <inheritdoc cref="ICliHandler" />
/// <typeparam name="TVerb">A class with a <c>[Verb]</c> attribute, and <c>[Option]</c> attributes on its properties.</typeparam>
public interface ICliHandler<TVerb> : ICliHandler
{
}

/// <summary>A command that does something.</summary>
/// <inheritdoc cref="ICliHandler{TVerb}" path="/typeparam" />
public abstract class CliActionHandler<TVerb> : ICliHandler<TVerb> where TVerb : class
{
    /// <summary>Does the work. An exception is logged, and the exit code is then 2 instead of 0.</summary>
    protected abstract Task Run(IServiceProvider services, TVerb args);

    /// <inheritdoc />
    public CliParseResult Run(ParseArgumentsOptions options, string[] args, object? verb) =>
        new(CliParseResultType.CliAction, async services =>
        {
            await using var scope = services.CreateAsyncScope();
            try
            {
                await Run(scope.ServiceProvider, (TVerb)verb!);
                return 0;
            }
            catch (Exception ex)
            {
                scope.ServiceProvider.GetRequiredService<ILogger<CliActionHandler<TVerb>>>().LogError(ex, "Operation failed");
                return 2;
            }
        });
}

/// <summary>Collects the commands below a word.</summary>
public interface IVerbCliHandlerBuilder
{
    /// <summary>Adds a command.</summary>
    void RegisterHandler<T>(ICliHandler<T> handler) where T : class;

    /// <summary>Adds a command whose options class is known at run time only.</summary>
    void RegisterHandler(Type verbType, ICliHandler handler);
}

/// <summary>A word with more commands below it, such as <c>database</c>.</summary>
/// <inheritdoc cref="ICliHandler{TVerb}" path="/typeparam" />
public abstract class CliVerbHandler<TVerb> : ICliHandler<TVerb>, IVerbCliHandlerBuilder where TVerb : class
{
    private readonly Dictionary<Type, ICliHandler> _handlers = [];

    /// <inheritdoc />
    public void RegisterHandler<T>(ICliHandler<T> handler) where T : class => _handlers[typeof(T)] = handler;

    /// <inheritdoc />
    public void RegisterHandler(Type verbType, ICliHandler handler) => _handlers[verbType] = handler;

    /// <summary>Adds the commands.</summary>
    protected abstract void RegisterHandlers(ParseArgumentsOptions options, IVerbCliHandlerBuilder builder);

    /// <inheritdoc />
    public CliParseResult Run(ParseArgumentsOptions options, string[] args, object? verb)
    {
        RegisterHandlers(options, this);
        var result = options.Parser.ParseArguments(ForeignSettings.Remove(args, _handlers.Keys, options.Parser.Settings), [.. _handlers.Keys]);
        if (result.Value == null)
            return new CliParseResult(CliParseResultType.CliError, errors: [.. result.Errors]);
        // The default command may be left out, so its first argument is not always its name.
        var name = result.Value.GetType().GetCustomAttribute<VerbAttribute>()?.Name;
        var rest = args.FirstOrDefault()?.Equals(name, StringComparison.OrdinalIgnoreCase) == true ? args[1..] : args;
        return _handlers[result.Value.GetType()].Run(options, rest, result.Value);
    }
}
