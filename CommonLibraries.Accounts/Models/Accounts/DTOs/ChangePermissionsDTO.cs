using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Accounts.DTOs;

/// <summary>All permissions that administrators give to an account.</summary>
internal sealed class ChangePermissionsDTO
{
    /// <summary>
    /// The names. Those that another one includes may be there, but are not stored. An empty list takes all away.
    /// </summary>
    [Required]
    public string[]? Permissions { get; set; }
}
