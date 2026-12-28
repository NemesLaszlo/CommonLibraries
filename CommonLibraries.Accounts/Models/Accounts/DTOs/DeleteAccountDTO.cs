using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Accounts.DTOs;

/// <summary>Shows that the signed-in user is the owner of the account.</summary>
internal sealed class DeleteAccountDTO
{
    /// <summary>The password. An account without one needs none: there, the sign-in must not be older than five minutes.</summary>
    [MaxLength(1000)]
    public string? Password { get; set; }
}
