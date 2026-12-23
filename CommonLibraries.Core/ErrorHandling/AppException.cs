using CommonLibraries.Core.ErrorHandling.DTOs;

namespace CommonLibraries;

/// <summary>An error that the caller of an API should see: it knows its HTTP status code and its response body.</summary>
/// <param name="message">The text for the caller.</param>
/// <param name="statusCode">The HTTP status code of the response.</param>
public abstract class AppException(string? message, int statusCode) : Exception(message)
{
    /// <summary>The HTTP status code of the response.</summary>
    public int StatusCode { get; set; } = statusCode;

    /// <summary>The text for the caller; it may be changed until the response is built.</summary>
    public string? Msg { get; set; } = message;

    /// <inheritdoc />
    public override string Message => Msg ?? "";

    /// <summary>Builds the response body.</summary>
    /// <param name="requestId">Identifies the request in the logs.</param>
    public abstract object BuildDto(string? requestId);
}

/// <summary>An <see cref="AppException"/> with a code from the application's own list of errors.</summary>
/// <typeparam name="TError">The application's error codes.</typeparam>
public class AppException<TError>(TError error, object? details, string? message, int statusCode = 500)
    : AppException(message, statusCode)
    where TError : Enum
{
    /// <summary>An error with the first code of the list and status 500.</summary>
    public AppException() : this(default!, null, null)
    {
    }

    /// <summary>An error without details.</summary>
    public AppException(TError error, string message, int statusCode = 500) : this(error, null, message, statusCode)
    {
    }

    /// <summary>The error code.</summary>
    public TError Error { get; set; } = error;

    /// <summary>Anything else the caller needs, such as the fields that were invalid.</summary>
    public object? Details { get; set; } = details;

    /// <inheritdoc />
    public override object BuildDto(string? requestId) => new ErrorResponseDTO<TError>
    {
        Error = Error,
        Message = Message,
        RequestId = requestId,
        Details = Details
    };
}
