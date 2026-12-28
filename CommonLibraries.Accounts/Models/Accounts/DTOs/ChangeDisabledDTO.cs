using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Accounts.DTOs;

/// <summary>Whether a user may sign in.</summary>
internal sealed class ChangeDisabledDTO
{
    /// <summary>True to disable the account. It has to be there, or an empty request would enable one.</summary>
    [Required]
    public bool? Disabled { get; set; }
}
