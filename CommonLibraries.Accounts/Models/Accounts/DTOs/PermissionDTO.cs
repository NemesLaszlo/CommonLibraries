namespace CommonLibraries.Accounts.Models.Accounts.DTOs;

/// <summary>A permission.</summary>
internal sealed class PermissionDTO
{
    public string Name { get; set; } = "";

    /// <summary>All that it includes, not only the direct ones.</summary>
    public IReadOnlyList<string> Includes { get; set; } = [];
}
