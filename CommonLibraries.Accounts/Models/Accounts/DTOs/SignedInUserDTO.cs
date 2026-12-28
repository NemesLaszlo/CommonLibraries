namespace CommonLibraries.Accounts.Models.Accounts.DTOs;

/// <summary>The signed-in user.</summary>
internal sealed class SignedInUserDTO
{
    public Guid Id { get; set; }

    public string UserName { get; set; } = "";

    public string DisplayName { get; set; } = "";

    public string? Email { get; set; }

    public bool EmailConfirmed { get; set; }

    /// <summary>All permissions of the user, also those that another one includes.</summary>
    public string[] Permissions { get; set; } = [];

    /// <summary>False when the application has to ask for its own fields first.</summary>
    public bool ProfileComplete { get; set; }
}
