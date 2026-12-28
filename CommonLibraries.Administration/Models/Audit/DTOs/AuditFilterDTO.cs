using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Administration.Models.Audit.DTOs;

/// <summary>Which entries of the audit to read, and in which order. Without a value there is no limit.</summary>
internal class AuditFilterDTO : IValidatableObject
{
    /// <summary>A part of the name of who did it, of the name of the account it is about, or of what else it is about.</summary>
    [MaxLength(256)]
    public string? Search { get; set; }

    /// <summary>One of these kinds.</summary>
    public string[] Kinds { get; set; } = [];

    /// <summary>The account that did it.</summary>
    public Guid? ActorId { get; set; }

    /// <summary>The account it is about.</summary>
    public Guid? AccountId { get; set; }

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
        if (Kinds.Append(Search).Any(text => text?.Contains('\0') == true))
            yield return new ValidationResult("The filter has a character that no entry can have.");
    }
}
