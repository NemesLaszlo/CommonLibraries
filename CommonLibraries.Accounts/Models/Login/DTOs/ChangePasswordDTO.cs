using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>A new password for the signed-in user.</summary>
internal sealed class ChangePasswordDTO
{
    /// <summary>The password until now.</summary>
    [Required, MaxLength(1000)]
    public string Password { get; set; } = "";

    /// <summary>10 to 200 characters.</summary>
    [Required, NewPassword]
    public string NewPassword { get; set; } = "";
}
