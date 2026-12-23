using CommonLibraries.AspNetCore.Settings;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CommonLibraries.AspNetCore.Filters;

/// <summary>Throws the error of <see cref="RequestFilterSettings.HandleInvalidInput"/> when the input is not valid.</summary>
public class ValidateModelStateFilter(RequestFilterSettings settings) : IAsyncActionFilter
{
    /// <inheritdoc />
    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next) =>
        !context.ModelState.IsValid && settings.HandleInvalidInput is { } handle
            ? throw handle(context, context.ModelState)
            : next();
}
