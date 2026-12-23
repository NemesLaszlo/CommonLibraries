namespace CommonLibraries.AspNetCore.Services.AppSettingsPatch;

/// <summary>The files of the update, in the content root of the application.</summary>
public class PatchAppSettingsConfig
{
    /// <summary>The settings of this installation.</summary>
    public string SettingsFile { get; set; } = "appsettings.json";

    /// <summary>All settings of this version, with comments and defaults.</summary>
    public string TemplateFile { get; set; } = "appsettings.template.json";

    /// <summary>True to remove settings that the template does not have. They stay by default; the backup has them either way.</summary>
    public bool RemoveUnknownSettings { get; set; }
}
