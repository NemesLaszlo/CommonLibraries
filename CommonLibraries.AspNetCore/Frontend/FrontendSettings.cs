namespace CommonLibraries.AspNetCore.Frontend;

/// <summary>One built frontend, such as an Angular, React or Vue app.</summary>
public class FrontendSettingsBase
{
    /// <summary>The folder with <c>index.html</c>, inside the web root (<c>wwwroot</c>).</summary>
    public string RootFolder { get; set; } = "Frontend";

    /// <summary>
    /// How long browsers may keep the files; null sends no cache header. <c>index.html</c> is checked on every load either
    /// way, because it names the files of the current build.
    /// </summary>
    public TimeSpan? CacheFor { get; set; }
}

/// <summary>The frontend at the root of the site, and more frontends next to it.</summary>
public class FrontendSettings : FrontendSettingsBase
{
    /// <summary>Frontends under a path of their own.</summary>
    public ExtraFrontendSettings[]? ExtraFrontendSettings { get; set; }
}

/// <summary>A frontend under a path of its own.</summary>
public class ExtraFrontendSettings : FrontendSettingsBase
{
    /// <summary>The path, such as <c>admin</c>.</summary>
    public required string UrlPrefix { get; set; }
}
