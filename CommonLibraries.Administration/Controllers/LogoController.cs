using CommonLibraries.Administration.Services.AppConfig.Logo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Administration.Controllers;

/// <summary>The logo of the application, for everybody: the login page and emails show it too.</summary>
[ApiController]
[AllowAnonymous]
[Route(LogoService.Path)]
internal sealed class LogoController(ILogoService logos, IApplicationLogoService current, IAdministrationErrors errors) : ControllerBase
{
    /// <summary>The picture. The key of an old logo leads to the one that counts now, so a logo in an old email goes on working.</summary>
    [HttpGet("{key}")]
    public async Task<IActionResult> GetLogo(string key, CancellationToken cancelToken)
    {
        // Only the picture itself may stay in a cache. What another key leads to can change.
        Response.Headers.CacheControl = "no-store";
        var logo = await logos.OpenAsync(key, cancelToken);
        if (logo == null)
        {
            var url = current.Url;
            if (url == null || url == LogoService.UrlOf(key))
                throw errors.Create(AdministrationError.NotFound, "There is no logo");
            return Redirect($"~{url}");
        }

        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        // An SVG can have scripts. Somebody who opens the address itself, and not a page with the picture, must not run them here.
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(logo.Content, logo.ContentType);
    }
}
