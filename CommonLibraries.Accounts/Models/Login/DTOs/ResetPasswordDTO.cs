using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>A new password for the token of a link.</summary>
internal sealed class ResetPasswordDTO
{
    [Required, MaxLength(100)]
    public string Token { get; set; } = "";

    /// <summary>10 to 200 characters.</summary>
    [Required, NewPassword]
    public string NewPassword { get; set; } = "";
}
