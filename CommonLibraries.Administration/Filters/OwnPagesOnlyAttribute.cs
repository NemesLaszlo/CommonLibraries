using CommonLibraries.Accounts.Middlewares;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Administration.Filters;

/// <summary>
/// For a GET that leaves an entry in the audit, such as a download. The accounts do not check requests that only read, so a link or a
/// picture on a page of another site could otherwise write entries in the name of an administrator.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class OwnPagesOnlyAttribute : Attribute, IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var request = context.HttpContext.Request;
        var check = context.HttpContext.RequestServices.GetRequiredService<OriginCheck>();
        if (isOpenedDirectly(request) || check.IsAllowed(request))
            return;
        await check.RefuseAsync(context.HttpContext);
        context.Result = new EmptyResult();
    }

    /// <summary>
    /// True when no page is behind the request: somebody typed the address or used a bookmark ("none"), or it does not come from a
    /// browser. Browsers leave the first header out without HTTPS, but still name the origin of a script of another site.
    /// </summary>
    private static bool isOpenedDirectly(HttpRequest request) => request.Headers["Sec-Fetch-Site"].ToString() switch
    {
        "none" => true,
        "" => request.Headers.Origin.Count == 0,
        _ => false
    };
}
