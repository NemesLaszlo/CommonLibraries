namespace CommonLibraries.Administration.Models.AppConfig.DTOs;

/// <summary>The logo of the application.</summary>
internal sealed class LogoDTO
{
    /// <summary>The path of the logo, or null when none counts.</summary>
    public string? Url { get; init; }

    /// <summary>Its content type, such as <c>image/png</c>, or null when none counts.</summary>
    public string? ContentType { get; init; }

    /// <summary>True when somebody uploaded one. It does not count on a node that ignores what was saved.</summary>
    public required bool Stored { get; init; }
}
