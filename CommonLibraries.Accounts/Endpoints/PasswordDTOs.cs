using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Endpoints;

/// <summary>Asks for an email with a link.</summary>
internal sealed class SendLinkDTO
{
    [Required, MaxLength(256)]
    public string UserNameOrEmail { get; set; } = "";
}

/// <summary>A new password for the token of a link.</summary>
internal sealed class ResetPasswordDTO
{
    [Required, MaxLength(100)]
    public string Token { get; set; } = "";

    /// <summary>10 to 200 characters.</summary>
    [Required, NewPassword]
    public string NewPassword { get; set; } = "";
}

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

/// <summary>The token of a link that proves an email address.</summary>
internal sealed class ConfirmEmailDTO
{
    [Required, MaxLength(100)]
    public string Token { get; set; } = "";
}

/// <summary>A new email address for the signed-in user.</summary>
internal sealed class ChangeEmailDTO
{
    [Required, PlainEmail, MaxLength(254)]
    public string Email { get; set; } = "";

    /// <summary>The password of the account.</summary>
    [Required, MaxLength(1000)]
    public string Password { get; set; } = "";
}
