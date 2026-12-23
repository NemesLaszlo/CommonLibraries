namespace CommonLibraries.AspNetCore.Services.ViewRender;

/// <summary>Renders Razor views to text, for example for an e-mail. Needs <c>AddControllersWithViews</c>.</summary>
public interface IViewRenderService
{
    /// <summary>Renders a view.</summary>
    /// <param name="viewName">A path such as <c>~/Views/Mail/Welcome.cshtml</c>, or a name in <c>Views/Shared</c>.</param>
    /// <param name="model">The model of the view.</param>
    /// <param name="fillViewBag">Sets values of the view's <c>ViewBag</c>.</param>
    /// <exception cref="InvalidOperationException">There is no such view.</exception>
    Task<string> RenderView(string viewName, object model, Action<dynamic>? fillViewBag = null);
}
