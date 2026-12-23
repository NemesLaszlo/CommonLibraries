using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;

namespace CommonLibraries.AspNetCore.Services.ViewRender;

internal sealed class ViewRenderService(IRazorViewEngine viewEngine, ITempDataProvider tempData, IServiceProvider services) : IViewRenderService
{
    public async Task<string> RenderView(string viewName, object model, Action<dynamic>? fillViewBag = null)
    {
        // A context of its own, so views can be rendered outside a request too, such as in a job.
        var http = new DefaultHttpContext { RequestServices = services };
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        // GetView takes paths, FindView takes names.
        var result = viewEngine.GetView(null, viewName, true);
        if (!result.Success)
        {
            var byName = viewEngine.FindView(action, viewName, true);
            if (!byName.Success)
                throw new InvalidOperationException($"The view '{viewName}' was not found in: " +
                    string.Join(", ", result.SearchedLocations.Concat(byName.SearchedLocations)));
            result = byName;
        }
        await using var writer = new StringWriter(CultureInfo.CurrentCulture);
        var view = new ViewContext(action, result.View,
            new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = model },
            new TempDataDictionary(http, tempData), writer, new HtmlHelperOptions());
        fillViewBag?.Invoke(view.ViewBag);
        await result.View.RenderAsync(view);
        return writer.ToString();
    }
}
