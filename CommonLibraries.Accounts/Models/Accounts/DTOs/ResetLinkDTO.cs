namespace CommonLibraries.Accounts.Models.Accounts.DTOs;

/// <summary>A link to a new password, for the administrator to hand over.</summary>
internal sealed class ResetLinkDTO
{
    /// <summary>The full address. It works once, for one hour. Whoever has it can take the account.</summary>
    public string Link { get; set; } = "";
}
