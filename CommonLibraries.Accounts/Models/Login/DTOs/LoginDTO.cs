using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>A name and a password.</summary>
internal sealed class LoginDTO
{
    [Required, MaxLength(256)]
    public string UserName { get; set; } = "";

    [Required, MaxLength(1000)]
    public string Password { get; set; } = "";
}
