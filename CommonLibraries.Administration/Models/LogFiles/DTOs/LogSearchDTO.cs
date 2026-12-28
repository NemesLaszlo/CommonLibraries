using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Administration.Models.LogFiles.DTOs;

/// <summary>Whose lines to search.</summary>
internal sealed class LogSearchDTO : IValidatableObject
{
    /// <summary>The id of the request, from an error message, an entry of the audit or an API error.</summary>
    [Required, MaxLength(200)]
    public string RequestId { get; set; } = "";

    /// <summary>
    /// When the request ended, as closely as somebody knows. Without it, the time of the API error with this id counts. With an offset;
    /// without one it is UTC.
    /// </summary>
    public DateTime? At { get; set; }

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // No column can have it, and PostgreSQL refuses to compare it.
        if (RequestId.Contains('\0'))
            yield return new ValidationResult("The id has a character that no id can have.", [nameof(RequestId)]);
    }
}
