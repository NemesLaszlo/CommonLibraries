using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>Refuses settings that break the rules of their class wherever they are read, and names each one in full.</summary>
internal sealed class SettingsValidator<TSettings>(SettingGroup group) : IValidateOptions<TSettings> where TSettings : class
{
    public ValidateOptionsResult Validate(string? name, TSettings options) => group.ProblemsOf(options) is { Count: > 0 } problems
        ? ValidateOptionsResult.Fail(problems.Select(p => p.ToString()))
        : ValidateOptionsResult.Success;
}
