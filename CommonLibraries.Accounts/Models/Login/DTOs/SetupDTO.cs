using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>The first administrator.</summary>
internal sealed class SetupDTO
{
    /// <summary>3 to 40 letters, digits, dots, underscores and hyphens.</summary>
    [Required, NewUserName]
    public string UserName { get; set; } = "";

    /// <summary>For a forgotten password. It is not needed for the setup.</summary>
    [PlainEmail, MaxLength(254)]
    public string? Email { get; set; }

    /// <summary>10 to 200 characters.</summary>
    [Required, NewPassword]
    public string Password { get; set; } = "";
}
