namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>Where a login is linked.</summary>
internal sealed class LinkStartDTO
{
    /// <summary>The address that the page opens next: that of the provider, or a page of this application that says why it does not work.</summary>
    public string Url { get; set; } = "";
}
