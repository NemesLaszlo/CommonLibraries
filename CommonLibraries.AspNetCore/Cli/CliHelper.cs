using System.Reflection;
using CommandLine;

namespace CommonLibraries.AspNetCore.Cli;

/// <summary>Reads the command line of an application that also has commands, such as <c>app database migrate</c>.</summary>
public static class CliHelper
{
    // Not a plain static field, because a process can have several applications, as in tests. What is set here also counts for the code
    // that runs after Parse, up to the end of the command.
    private static readonly AsyncLocal<bool> isCommand = new();

    /// <summary>True when the command line has a command, so that the application does its work and ends.</summary>
    internal static bool IsCommand => isCommand.Value;

    /// <summary>
    /// Finds the command. Nothing runs yet: build the application first, then call <see cref="CliParseResult.CliAction"/> when
    /// there is one, or start the application when the result is <see cref="CliParseResultType.Run"/>.
    /// </summary>
    public static CliParseResult Parse(string[] args, Action<ParseArgumentsOptions> configure)
    {
        isCommand.Value = false;
        var options = new ParseArgumentsOptions();
        configure(options);
        // Tools that load the application, such as NSwag, pass this argument and no command.
        if (options.ToolHook && args.FirstOrDefault()?.Trim().StartsWith("--applicationName=", StringComparison.OrdinalIgnoreCase) == true)
            return new CliParseResult(CliParseResultType.Tool);
        // Without this check a mistyped command would start the application, because "run" is the default. Arguments such as
        // "--urls=..." and "urls=..." belong to ASP.NET Core.
        if (args.FirstOrDefault() is { } first && !first.StartsWith('-') && !first.StartsWith('/') && !first.Contains('=')
            && !options.RootHandlers.Keys.Select(nameOf).Concat(["help", "version"]).Contains(first, StringComparer.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"Unknown command: {first}");
            args = ["help"];
        }
        var result = new RootCliHandler().Run(options, args, null);
        isCommand.Value = result.Result == CliParseResultType.CliAction;
        return result;
    }

    private static string? nameOf(Type verb) => verb.GetCustomAttribute<VerbAttribute>()?.Name;

    private sealed class RootCliHandler : CliVerbHandler<object>
    {
        protected override void RegisterHandlers(ParseArgumentsOptions options, IVerbCliHandlerBuilder builder)
        {
            foreach (var (verb, handler) in options.RootHandlers)
                builder.RegisterHandler(verb, handler);
        }
    }
}

/// <summary>The default command: start the application.</summary>
[Verb("run", isDefault: true, HelpText = "Runs the application")]
public class RunVerb
{
}

/// <summary>What the command line asks for.</summary>
public class CliParseResult
{
    internal CliParseResult(CliParseResultType result, Func<IServiceProvider, Task<int>>? action = null, Error[]? errors = null)
    {
        Result = result;
        CliAction = action;
        CliError = errors;
    }

    /// <summary>The kind of the result.</summary>
    public CliParseResultType Result { get; }

    /// <summary>Runs the command and returns the exit code; null unless the result is <see cref="CliParseResultType.CliAction"/>.</summary>
    public Func<IServiceProvider, Task<int>>? CliAction { get; }

    /// <summary>What was wrong; null unless the result is <see cref="CliParseResultType.CliError"/>.</summary>
    public Error[]? CliError { get; }
}

/// <summary>The kinds of <see cref="CliParseResult"/>.</summary>
public enum CliParseResultType
{
    /// <summary>Start the application.</summary>
    Run,

    /// <summary>Run <see cref="CliParseResult.CliAction"/> and exit with its code.</summary>
    CliAction,

    /// <summary>A tool loads the application, only to look at it.</summary>
    Tool,

    /// <summary>The arguments are wrong, or help was asked for. The text is on the console already: exit.</summary>
    CliError
}
