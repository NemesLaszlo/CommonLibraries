using System.ComponentModel.DataAnnotations;
using CommonLibraries.Core.Pagination;

namespace CommonLibraries.Accounts.Models.Accounts.DTOs;

/// <summary>Which page of the accounts to read, and in which order.</summary>
internal sealed class QueryAccountDTO : SimpleOrderByInputDTO<AccountOrder>, IQueryInput, IValidatableObject
{
    private int? _count;

    /// <summary>A part of the user name, the display name or the email address. Upper and lower case are the same.</summary>
    [MaxLength(256)]
    public string? Search { get; set; }

    /// <summary>The most accounts of the page. Never null, because that would mean all of them.</summary>
    [Range(1, 200)]
    public int? Count
    {
        get => _count ?? 50;
        set => _count = value;
    }

    [Range(0, int.MaxValue)]
    public int? Offset { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // No column can have it, and PostgreSQL refuses to compare it.
        if (Search?.Contains('\0') == true)
            yield return new ValidationResult("The search has a character that no account can have.", [nameof(Search)]);
    }
}
