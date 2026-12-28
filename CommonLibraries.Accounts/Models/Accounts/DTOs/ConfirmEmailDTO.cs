using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Accounts.DTOs;

/// <summary>The token of a link that proves an email address.</summary>
internal sealed class ConfirmEmailDTO
{
    [Required, MaxLength(100)]
    public string Token { get; set; } = "";
}
