using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.AspNetCore.Filters;
using CommonLibraries.Core.ErrorHandling;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Administration.Services.ApiErrors;

/// <summary>
/// Takes from a failed request what an administrator needs, and nothing that somebody typed: no query, no header, no body, no text of an
/// unexpected exception. Never throws and never waits, because the caller still has to get the answer.
/// </summary>
internal sealed class ApiErrorRecorder(ApiErrorQueue queue, ServerName server, TimeProvider clock, ILogger<ApiErrorRecorder> log)
{
    /// <summary>An error that a controller answered with.</summary>
    /// <param name="http">The request.</param>
    /// <param name="status">The status of the answer.</param>
    /// <param name="exception">What was thrown.</param>
    /// <param name="answer">The body of the answer, or null when the application built one of its own form.</param>
    public void Record(HttpContext http, int status, Exception exception, IErrorResponse? answer)
    {
        var thrown = exception is AggregateException { InnerExceptions: [var first, ..] } ? first : exception;
        record(http, status, http.Request.Path.Value, http.Request.RouteValues, answer?.Code, answer?.Message ?? (thrown as AppException)?.Message,
            thrown is AppException ? null : thrown);
    }

    /// <summary>An error that no controller caught. Nobody knows here what the application will answer.</summary>
    /// <param name="http">The request.</param>
    /// <param name="exception">What was thrown.</param>
    /// <param name="path">The path that failed.</param>
    /// <param name="routeValues">The values in it.</param>
    public void RecordUncaught(HttpContext http, Exception exception, string? path, RouteValueDictionary? routeValues) =>
        record(http, exception switch
        {
            BadHttpRequestException bad => bad.StatusCode,
            AppException error => error.StatusCode,
            _ => StatusCodes.Status500InternalServerError
        }, path, routeValues, null, null, exception);

    private void record(HttpContext http, int status, string? path, RouteValueDictionary? routeValues, string? code, string? message, Exception? unexpected)
    {
        try
        {
            // Somebody who closes the page gets no answer, so there is no error either.
            if (http.RequestAborted.IsCancellationRequested)
                return;
            var account = SignedInUser.AccountOf(http.User);
            // Everybody on the internet can cause the others of a visitor, such as an address that does not exist.
            if (status < (account == null ? StatusCodes.Status500InternalServerError : StatusCodes.Status400BadRequest) || !queue.HasRoomFor(account))
                return;
            queue.Add(new ApiError
            {
                At = clock.GetUtcNow().UtcDateTime,
                Status = status,
                Code = code?.ToColumn(ApiError.CodeLength),
                Message = message == null ? null : RequestUrlRedactor.RedactUrlsIn(message).ToColumn(ApiError.MessageLength),
                ExceptionType = nameOf(unexpected)?.ToColumn(ApiError.ExceptionTypeLength),
                Method = http.Request.Method.ToColumn(ApiError.MethodLength),
                Path = redact(http.Request.PathBase.Value + path, routeValues).ToColumn(ApiError.PathLength),
                AccountId = account,
                Server = server.Value,
                RequestId = http.TraceIdentifier.ToColumn(ApiError.RequestIdLength)
            });
        }
        catch (Exception ex)
        {
            queue.CountLost(1);
            log.LogDebug(ex, "An error of the API could not be written down");
        }
    }

    /// <summary>
    /// Hides credentials in the path. One is a part of the address in links such as <c>/invitations/{token}</c>, where the name of the
    /// route value tells it.
    /// </summary>
    private static string redact(string path, RouteValueDictionary? routeValues)
    {
        foreach (var (name, value) in routeValues ?? [])
            if (value?.ToString() is { Length: > 0 } text && RequestUrlRedactor.IsSensitive(name))
                path = path.Replace(text, RequestUrlRedactor.RedactedValue, StringComparison.Ordinal);
        return RequestUrlRedactor.RedactUrlsIn(RequestUrlRedactor.RedactPathAndQuery(path));
    }

    // The full name of a generic class has the version and the key of every assembly in it.
    private static string? nameOf(Exception? exception) => exception?.GetType() switch
    {
        null => null,
        { IsGenericType: true } type => type.GetGenericTypeDefinition().FullName,
        var type => type.FullName
    };
}
