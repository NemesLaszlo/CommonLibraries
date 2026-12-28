namespace CommonLibraries.Administration.Models.AppConfig.DTOs;

/// <summary>All settings that administrators change.</summary>
internal sealed class AppConfigDTO
{
    /// <summary>
    /// The node that answers. <see cref="UseStored"/> and the defaults come from its own file and environment. What was saved is the same
    /// on all nodes.
    /// </summary>
    public required string AnsweredBy { get; init; }

    /// <summary>Goes up with each save. Send it with the next one.</summary>
    public required long Version { get; init; }

    /// <summary>
    /// False when <c>Administration:Settings:UseStored</c> is false on the node that answers. Then nothing that was saved counts, and
    /// the page can only remove it.
    /// </summary>
    public required bool UseStored { get; init; }

    /// <summary>The settings in their groups.</summary>
    public required SettingGroupDTO[] Groups { get; init; }

    /// <summary>The logo, or null when the application has no store for one.</summary>
    public LogoDTO? Logo { get; init; }

    /// <summary>Names of saved settings that this version of the application does not have. A reset removes them.</summary>
    public required string[] Unknown { get; init; }
}
