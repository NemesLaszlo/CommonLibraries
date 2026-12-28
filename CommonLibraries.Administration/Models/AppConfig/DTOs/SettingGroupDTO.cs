namespace CommonLibraries.Administration.Models.AppConfig.DTOs;

/// <summary>Settings that belong together.</summary>
internal sealed class SettingGroupDTO
{
    /// <summary>The name of the section, such as <c>Administration:App</c>.</summary>
    public required string Name { get; init; }

    /// <summary>The settings.</summary>
    public required SettingFieldDTO[] Fields { get; init; }
}
