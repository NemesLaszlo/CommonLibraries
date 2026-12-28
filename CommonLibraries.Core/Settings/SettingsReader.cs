using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Core.Settings;

/// <summary>
/// Reads settings at the start and collects every mistake as a sentence, so whoever installs the application sees all of them at once. .NET
/// alone stops at the first one, shows its value, which can be a password, and leaves out an entry of a list that it cannot read.
/// </summary>
/// <param name="configuration">The settings.</param>
public sealed class SettingsReader(IConfiguration configuration)
{
    private readonly List<string> _problems = [];

    /// <summary>What is wrong with the settings, one sentence each. Empty when the application can start.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>The value of a setting, or null when it is missing or empty.</summary>
    /// <param name="path">The path, such as <c>EmailSettings:SmtpHost</c>.</param>
    public string? ReadText(string path) => string.IsNullOrWhiteSpace(configuration[path]) ? null : configuration[path];

    /// <summary>Reads a setting that names one of several choices. It takes no numbers, because nobody can see what they mean.</summary>
    /// <param name="path">The path, such as <c>CacheSettings:Type</c>.</param>
    /// <returns>The choice. When the setting is empty or wrong, the one with the number 0.</returns>
    public T ReadChoice<T>(string path) where T : struct, Enum
    {
        var text = ReadText(path);
        if (text == null)
            return default;

        var choices = Enum.GetNames<T>();
        if (choices.Contains(text, StringComparer.OrdinalIgnoreCase))
            return Enum.Parse<T>(text, ignoreCase: true);

        AddProblem($"{path} is \"{text}\", but it has to be one of {string.Join(", ", choices)}.");
        return default;
    }

    /// <summary>Reads a section. A value of the wrong form becomes a problem that names the setting and not the value.</summary>
    /// <param name="path">The path of the section.</param>
    /// <returns>The settings. Only their defaults when a value has the wrong form.</returns>
    public T ReadSection<T>(string path) where T : class, new()
    {
        var section = configuration.GetSection(path);
        var mistakes = SettingForms.FindMistakes(section, typeof(T)).ToArray();
        foreach (var mistake in mistakes)
            AddProblem(mistake);

        return mistakes.Length > 0 ? new T() : section.Get<T>() ?? new T();
    }

    /// <summary>Adds a problem for each of these settings that is empty.</summary>
    /// <param name="because">What makes them necessary, such as <c>FileStorage:Type is "S3"</c>.</param>
    /// <param name="paths">The paths of the settings.</param>
    public void Require(string because, params string[] paths)
    {
        foreach (var path in paths.Where(p => ReadText(p) == null))
            AddProblem($"{because}, but {path} is empty.");
    }

    /// <summary>Adds a problem that the application found itself. When two features find the same one, it is there once.</summary>
    /// <param name="problem">A full sentence, without the value when that can be a secret.</param>
    public void AddProblem(string problem)
    {
        if (!_problems.Contains(problem))
            _problems.Add(problem);
    }
}
