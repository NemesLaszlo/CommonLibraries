using System.Reflection;
using CommandLine;

namespace CommonLibraries.AspNetCore.Cli;

/// <summary>
/// Settings on the command line, such as <c>--ConnectionStrings:Schema=</c>, belong to ASP.NET Core. The parser ignores names that it does not
/// know, but it refuses some of their forms first: an empty value, one with a line break, and a name of one letter.
/// </summary>
internal static class ForeignSettings
{
    /// <returns>
    /// The arguments without the settings that are no option of the command. An option with an empty value stays, so the parser refuses it: a
    /// command must not go on with the application's own database because the connection string of another one is missing.
    /// </returns>
    public static string[] Remove(string[] args, IReadOnlyCollection<Type> verbs, ParserSettings settings)
    {
        // A parser of the application can be stricter, or take everything after "--" as it is.
        if (args.Length == 0 || !settings.IgnoreUnknownArguments || settings.EnableDashDash)
            return args;

        var comparer = settings.CaseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        var verb = verbs.FirstOrDefault(v => hasName(v, args[0], comparer)) ?? verbs.FirstOrDefault(v => verbOf(v)?.IsDefault == true);
        if (verb == null)
            return args;

        var options = optionsOf(verb).ToHashSet(comparer);
        var kept = args.Where(a => !isForeign(a, options)).ToArray();
        // Without the first argument, the parser would take the next one for a command.
        return isForeign(args[0], options) ? [verbOf(verb)!.Name, .. kept] : kept;
    }

    private static bool isForeign(string argument, HashSet<string> options)
    {
        var end = argument.IndexOf('=', StringComparison.Ordinal);
        return end >= 0 && argument.StartsWith("--", StringComparison.Ordinal) && !options.Contains(argument[2..end]);
    }

    private static bool hasName(Type verb, string name, StringComparer comparer) =>
        verbOf(verb) is { } attribute && attribute.Aliases.Prepend(attribute.Name).Contains(name, comparer);

    private static VerbAttribute? verbOf(Type verb) => verb.GetCustomAttribute<VerbAttribute>();

    // An option can also be on a property of an interface.
    private static IEnumerable<string> optionsOf(Type verb) =>
        from type in verb.GetInterfaces().Append(verb)
        from property in type.GetProperties()
        let option = property.GetCustomAttribute<OptionAttribute>()
        where option != null
        select option.LongName.Length > 0 ? option.LongName : property.Name;
}
