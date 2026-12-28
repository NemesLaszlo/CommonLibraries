using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>Asks for an email with a link.</summary>
internal sealed class SendLinkDTO
{
    [Required, MaxLength(256)]
    public string UserNameOrEmail { get; set; } = "";
}
