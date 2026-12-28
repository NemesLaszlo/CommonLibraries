using System.Text.Json.Serialization;

namespace CommonLibraries.Accounts.Models.Accounts.DTOs;

/// <summary>An account, for the page of the users.</summary>
internal sealed class AccountDTO
{
    public Guid Id { get; set; }

    public string UserName { get; set; } = "";

    public string DisplayName { get; set; } = "";

    public string? Email { get; set; }

    public bool EmailConfirmed { get; set; }

    /// <summary>Where the user comes from. By its name, also when the application writes its own enums as numbers.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<AccountSource>))]
    public AccountSource Source { get; set; }

    /// <summary>
    /// What administrators gave, without what it includes and without <c>Public</c>. This is the list that a change replaces.
    /// </summary>
    public string[] Permissions { get; set; } = [];

    /// <summary>What the settings and the groups of the company directory give. It can only be changed there.</summary>
    public string[] PermissionsFromDirectory { get; set; } = [];

    public bool Disabled { get; set; }

    /// <summary>When the account was created (UTC).</summary>
    public DateTime Created { get; set; }

    /// <summary>The names of the providers with which the user signs in, such as <c>google</c>, or <c>directory</c>.</summary>
    public string[] Logins { get; set; } = [];
}
