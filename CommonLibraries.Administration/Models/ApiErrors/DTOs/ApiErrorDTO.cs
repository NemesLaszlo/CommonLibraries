namespace CommonLibraries.Administration.Models.ApiErrors.DTOs;

/// <summary>Everything that is stored of an error.</summary>
internal sealed class ApiErrorDTO : ApiErrorItemDTO
{
    /// <summary>The message that the caller got, or null for an error outside the controllers.</summary>
    public string? Message { get; init; }

    /// <summary>The class of an exception that nobody expected. Its text is in the log only.</summary>
    public string? ExceptionType { get; init; }

    /// <summary>The server that answered.</summary>
    public required string Server { get; init; }

    /// <summary>The id of the request, which the answer and its lines in the log have too.</summary>
    public required string RequestId { get; init; }
}
