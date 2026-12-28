using CommonLibraries.Administration.Services.ApiErrors;
using CommonLibraries.Core.ErrorHandling;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CommonLibraries.Administration.Filters;

/// <summary>
/// Writes down the exceptions of controllers after <c>ExceptionHandlingFilter</c> has turned them into an answer. What that filter leaves
/// alone goes on to <see cref="ApiErrorHandler"/>. An action that builds an error answer itself is not seen.
/// </summary>
internal sealed class ApiErrorFilter(ApiErrorRecorder recorder) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        if (executed is { ExceptionHandled: true, Exception: { } exception, Result: JsonResult { StatusCode: { } status } answer })
            recorder.Record(context.HttpContext, status, exception, answer.Value as IErrorResponse);
    }
}
