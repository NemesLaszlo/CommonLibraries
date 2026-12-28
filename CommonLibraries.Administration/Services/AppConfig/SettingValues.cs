using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>
/// What saved settings amount to: which of them count, and the value that each setting has then. A saved value that breaks a rule does not
/// count, because a new version of the application may have other rules and has to start all the same. When the rules of a class are
/// broken by several values together, none of this class counts.
/// </summary>
internal sealed class SettingValues
{
    private readonly Dictionary<string, object> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _counting = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _ignored = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<SettingGroup, IReadOnlyList<SettingProblem>> _broken = [];

    /// <param name="groups">All settings of the page.</param>
    /// <param name="defaults">The configuration without the saved settings.</param>
    /// <param name="stored">The saved texts by the names of their settings.</param>
    public SettingValues(IEnumerable<SettingGroup> groups, IConfiguration defaults, IReadOnlyDictionary<string, string> stored)
    {
        var unknown = new HashSet<string>(stored.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            unknown.ExceptWith(group.Fields.Select(field => field.Name));
            add(group, defaults, stored);
        }
        Unknown = [.. unknown.Order(StringComparer.Ordinal)];
    }

    /// <summary>The saved texts that count, by the names of their settings.</summary>
    public IReadOnlyDictionary<string, string> Counting => _counting;

    /// <summary>The settings whose saved value does not count, with the reason.</summary>
    public IReadOnlyDictionary<string, string> Ignored => _ignored;

    /// <summary>The groups whose values break a rule together, with what is wrong.</summary>
    public IReadOnlyDictionary<SettingGroup, IReadOnlyList<SettingProblem>> Broken => _broken;

    /// <summary>The names of saved settings that the application does not have.</summary>
    public IReadOnlyList<string> Unknown { get; }

    /// <summary>The value that a setting has.</summary>
    public object this[SettingField field] => _values[field.Name];

    private void add(SettingGroup group, IConfiguration defaults, IReadOnlyDictionary<string, string> stored)
    {
        var valid = validOf(group, stored);
        var settings = group.Read(defaults);

        if (valid.Count > 0)
        {
            var changed = group.Read(new ConfigurationBuilder().AddConfiguration(defaults).AddInMemoryCollection(valid).Build());
            var problems = group.ProblemsOf(changed);
            if (problems.Count == 0)
                settings = changed;
            else
            {
                _broken[group] = problems;
                foreach (var name in valid.Keys)
                    _ignored[name] = string.Join(" ", problems.Select(p => p.Message).Distinct());
                valid.Clear();
            }
        }

        foreach (var (name, text) in valid)
            _counting[name] = text!;
        foreach (var field in group.Fields)
            _values[field.Name] = field.Property.GetValue(settings)!;
    }

    /// <summary>The saved texts of a group that are right for themselves. The others are ignored.</summary>
    private Dictionary<string, string?> validOf(SettingGroup group, IReadOnlyDictionary<string, string> stored)
    {
        var valid = new Dictionary<string, string?>();
        foreach (var field in group.Fields)
        {
            var text = stored.GetValueOrDefault(field.Name);
            if (text == null)
                continue;

            var problem = group.ProblemOf(field, field.Read(text));
            if (problem == null)
                valid[field.Name] = text;
            else
                _ignored[field.Name] = problem;
        }
        return valid;
    }
}
