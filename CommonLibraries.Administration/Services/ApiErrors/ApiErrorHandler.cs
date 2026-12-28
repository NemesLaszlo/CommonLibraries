using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Administration.Services.ApiErrors;

/// <summary>
/// Sees the errors that no controller caught, when the application uses <c>UseExceptionHandler</c>. It only writes them down; the
/// application answers as before.
/// </summary>
internal sealed class ApiErrorHandler(ApiErrorRecorder recorder) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // The request can have the address of the error page already.
        var failed = httpContext.Features.Get<IExceptionHandlerPathFeature>();
        recorder.RecordUncaught(httpContext, exception, failed?.Path ?? httpContext.Request.Path.Value, failed?.RouteValues);
        return ValueTask.FromResult(false);
    }
}
