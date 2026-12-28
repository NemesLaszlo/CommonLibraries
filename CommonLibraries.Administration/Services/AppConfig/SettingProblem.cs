namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>Something that is wrong with a setting.</summary>
/// <param name="Name">The full name of the setting, or that of the section when it is about several.</param>
/// <param name="Message">A sentence for people.</param>
internal sealed record SettingProblem(string Name, string Message)
{
    public override string ToString() => $"{Name}: {Message}";
}
