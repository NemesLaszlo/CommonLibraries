namespace CommonLibraries.Core.ErrorHandling.DTOs;

/// <summary>The body of every failed response.</summary>
/// <typeparam name="TError">The application's error codes.</typeparam>
public class ErrorResponseDTO<TError> : IErrorResponse where TError : Enum
{
    /// <summary>Identifies the request in the logs.</summary>
    public string? RequestId { get; init; }

    /// <summary>The error code.</summary>
    public required TError Error { get; set; }

    /// <summary>The text for the caller.</summary>
    public string? Message { get; set; }

    /// <summary>Anything else the caller needs, such as the fields that were invalid.</summary>
    public object? Details { get; set; }

    string IErrorResponse.Code => Error.ToString();
}
