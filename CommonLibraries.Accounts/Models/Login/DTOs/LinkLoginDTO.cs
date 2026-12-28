using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>Begins to link a login at a provider.</summary>
internal sealed class LinkLoginDTO
{
    /// <summary>The password of the account. An account without one needs a sign-in in the last five minutes instead.</summary>
    [MaxLength(1000)]
    public string? Password { get; set; }

    /// <summary>The path in this application to come back to; the start page without it.</summary>
    [MaxLength(1000)]
    public string? ReturnUrl { get; set; }
}
