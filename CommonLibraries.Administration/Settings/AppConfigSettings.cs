namespace CommonLibraries.Administration.Settings;

/// <summary>
/// The section <c>Administration:Settings</c>. It is read from the file and the environment only, never from the database, so it still
/// helps when a stored value locks everybody out. Changes need a restart.
/// </summary>
internal class AppConfigSettings
{
    public const string Section = ServerSettings.Section + ":Settings";

    /// <summary>
    /// True (default) when what administrators saved on the app configuration page wins over the file and the environment. When false, nothing
    /// that was saved counts.
    /// </summary>
    public bool UseStored { get; set; } = true;
}
