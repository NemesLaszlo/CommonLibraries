namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>A login at a provider that the user has linked.</summary>
internal sealed class LinkedLoginDTO
{
    /// <summary><c>microsoft</c>, <c>google</c> or <c>okta</c>.</summary>
    public string Provider { get; set; } = "";
}
