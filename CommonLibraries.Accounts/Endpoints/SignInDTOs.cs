using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Endpoints;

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

/// <summary>A name and a password.</summary>
internal sealed class LoginDTO
{
    [Required, MaxLength(256)]
    public string UserName { get; set; } = "";

    [Required, MaxLength(1000)]
    public string Password { get; set; } = "";
}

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
