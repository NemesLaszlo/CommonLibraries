using CommonLibraries.AspNetCore.Settings;
using CommonLibraries.Core.Services.Request;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog.Context;

namespace CommonLibraries.AspNetCore.Filters;

/// <summary>
/// Logs every request under its id, and turns an <see cref="AppException"/> into its response. Other exceptions go through
/// <see cref="RequestFilterSettings.HandleUnhandledException"/> first.
/// </summary>
public class ExceptionHandlingFilter(
    RequestFilterSettings settings,
    IRequestIdService requestService,
    IOptions<JsonOptions> jsonOptions,
    ILogger<ExceptionHandlingFilter> log)
    : IAsyncActionFilter
{
    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        using var _ = LogContext.PushProperty("RequestId", requestService.RequestId);
        log.LogInformation("Request starting on {Method} {Url}",
            RequestUrlRedactor.EncodeControlCharacters(http.Request.Method), RequestUrlRedactor.FormatForLog(http.Request));
        if (log.IsEnabled(LogLevel.Debug))
            log.LogDebug("Incoming headers:\n{Headers}", RequestHeaderRedactor.Format(http.Request.Headers));

        var executed = await next();
        if (executed.Exception == null || executed.ExceptionHandled)
        {
            log.LogInformation("Request finished successfully");
            return;
        }

        var exception = executed.Exception is AggregateException { InnerExceptions: [var first, ..] } ? first : executed.Exception;
        if (exception is OperationCanceledException && http.RequestAborted.IsCancellationRequested)
        {
            log.LogInformation("Request was canceled by the caller");
            executed.ExceptionHandled = true;
            return;
        }

        var error = exception as AppException;
        // A 4xx status means that the caller has to change something, not the application.
        if (error is { StatusCode: < 500 })
            log.LogWarning("Request failed with status {StatusCode}: {Message}", error.StatusCode, error.Message);
        else if (error != null)
            log.LogError(error, "Request failed with status {StatusCode}", error.StatusCode);
        else
        {
            log.LogError(exception, "Request failed: unhandled exception");
            error = settings.HandleUnhandledException?.Invoke(exception);
        }
        // Too late for another response, or nobody knows how to build one: ASP.NET Core ends the request.
        if (error == null || http.Response.HasStarted)
            return;
        executed.ExceptionHandled = true;
        executed.Result = new JsonResult(error.BuildDto(requestService.RequestId), jsonOptions.Value.JsonSerializerOptions)
        {
            StatusCode = error.StatusCode
        };
    }
}
