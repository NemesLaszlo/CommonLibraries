using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Administration.Models.ApiErrors.DTOs;

/// <summary>Which errors to read, and in which order. Without a value there is no limit.</summary>
internal class ApiErrorFilterDTO : IValidatableObject
{
    /// <summary>A part of the user name or of the path.</summary>
    [MaxLength(256)]
    public string? Search { get; set; }

    /// <summary>One of these error codes.</summary>
    public string[] Codes { get; set; } = [];

    /// <summary>The HTTP status.</summary>
    public int? Status { get; set; }

    /// <summary>The account that sent the request.</summary>
    public Guid? AccountId { get; set; }

    /// <summary>The name of the server that answered.</summary>
    [MaxLength(ApiError.ServerLength)]
    public string? Server { get; set; }

    /// <summary>The id of the request, which somebody read in the error message.</summary>
    [MaxLength(ApiError.RequestIdLength)]
    public string? RequestId { get; set; }

    /// <summary>The first moment, with an offset; without one it is UTC.</summary>
    public DateTime? From { get; set; }

    /// <summary>The first moment that is too late, such as midnight after the last day.</summary>
    public DateTime? To { get; set; }

    /// <summary>True for the oldest first.</summary>
    public bool OrderByAsc { get; set; }

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // No column can have it, and PostgreSQL refuses to compare it.
        if (Codes.Append(Search).Append(Server).Append(RequestId).Any(text => text?.Contains('\0') == true))
            yield return new ValidationResult("The filter has a character that no error can have.");
    }
}
