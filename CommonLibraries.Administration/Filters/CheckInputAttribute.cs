using CommonLibraries.Administration.Services;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Administration.Filters;

/// <summary>
/// Refuses input that does not fit its model. The filters of the application do that first when they are set up for it; without
/// them, actions would run with input that nobody has checked.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class CheckInputAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.ModelState.IsValid)
            return;
        var problems = context.ModelState.Where(s => s.Value!.Errors.Count > 0)
            .ToDictionary(s => s.Key, s => s.Value!.Errors.Select(e => e.ErrorMessage).ToArray());
        throw context.HttpContext.RequestServices.GetRequiredService<IAdministrationErrors>()
            .Create(AdministrationError.InvalidInput, "The input is not valid", problems);
    }
}
