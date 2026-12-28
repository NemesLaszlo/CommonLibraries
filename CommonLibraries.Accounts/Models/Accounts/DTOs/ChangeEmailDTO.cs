using System.ComponentModel.DataAnnotations;
using CommonLibraries.Accounts.Models.Login.DTOs;

namespace CommonLibraries.Accounts.Models.Accounts.DTOs;

/// <summary>A new email address for the signed-in user.</summary>
internal sealed class ChangeEmailDTO
{
    [Required, PlainEmail, MaxLength(254)]
    public string Email { get; set; } = "";

    /// <summary>The password of the account.</summary>
    [Required, MaxLength(1000)]
    public string Password { get; set; } = "";
}
