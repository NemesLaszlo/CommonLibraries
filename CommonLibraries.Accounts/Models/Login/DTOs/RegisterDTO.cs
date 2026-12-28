using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>A new account.</summary>
/// <typeparam name="TFields">The application's own fields.</typeparam>
internal sealed class RegisterDTO<TFields> where TFields : class
{
    /// <summary>3 to 40 letters, digits, dots, underscores and hyphens.</summary>
    [Required, NewUserName]
    public string UserName { get; set; } = "";

    [Required, PlainEmail, MaxLength(254)]
    public string Email { get; set; } = "";

    /// <summary>10 to 200 characters.</summary>
    [Required, NewPassword]
    public string Password { get; set; } = "";

    /// <summary>The application's own fields. Without them, the user completes the profile later.</summary>
    public TFields? Profile { get; set; }
}
