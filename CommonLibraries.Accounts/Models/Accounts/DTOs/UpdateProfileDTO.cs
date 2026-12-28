using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Accounts.DTOs;

/// <summary>What users change about themselves. What is missing stays as it is.</summary>
/// <typeparam name="TFields">The application's own fields.</typeparam>
internal sealed class UpdateProfileDTO<TFields> where TFields : class
{
    /// <summary>The name that others see.</summary>
    [StringLength(256, MinimumLength = 1), RegularExpression(@".*\S.*")]
    public string? DisplayName { get; set; }

    /// <summary>The application's own fields.</summary>
    public TFields? Profile { get; set; }
}
