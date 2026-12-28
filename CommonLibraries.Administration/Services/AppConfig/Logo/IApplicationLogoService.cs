using CommonLibraries.Administration.Models.AppConfig;

namespace CommonLibraries.Administration.Services.AppConfig.Logo;

/// <summary>The logo that an administrator uploaded, for the pages and the emails of the application. Works without a request too.</summary>
public interface IApplicationLogoService
{
    /// <summary>
    /// The path of the logo, such as <c>/api/administration/logo/0f8a….png</c>, or null when nobody uploaded one. Everybody may open it.
    /// Each logo has a path of its own, and an old path leads to the new logo. An email needs the address of the application in front of
    /// it, and so does an application below a path of a server.
    /// </summary>
    string? Url { get; }

    /// <summary>Opens the logo, for example to put it into an email. Null when nobody uploaded one, or when its file is gone.</summary>
    Task<ApplicationLogo?> OpenAsync(CancellationToken cancelToken = default);
}
