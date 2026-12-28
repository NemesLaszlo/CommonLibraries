namespace CommonLibraries.Administration.Models.ApiErrors.DTOs;

/// <summary>An error in the list.</summary>
internal class ApiErrorItemDTO
{
    /// <summary>The id, to read the rest.</summary>
    public Guid Id { get; init; }

    /// <summary>When it happened (UTC).</summary>
    public DateTime At { get; init; }

    /// <summary>The HTTP status of the answer.</summary>
    public int Status { get; init; }

    /// <summary>The application's error code, or null for an error outside the controllers.</summary>
    public string? Code { get; init; }

    /// <summary>The HTTP method.</summary>
    public required string Method { get; init; }

    /// <summary>The path, without the query string.</summary>
    public required string Path { get; init; }

    /// <summary>The account that sent the request, or null for a visitor.</summary>
    public Guid? AccountId { get; init; }

    /// <summary>The name of this account now, or null when it was deleted.</summary>
    public string? UserName { get; init; }
}
