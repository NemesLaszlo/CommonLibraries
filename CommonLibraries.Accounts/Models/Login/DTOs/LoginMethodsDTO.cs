namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>What a login page can offer.</summary>
internal sealed class LoginMethodsDTO
{
    /// <summary>Name and password of an account of the application.</summary>
    public required bool Local { get; init; }

    /// <summary>Name and password of the directory.</summary>
    public required bool Directory { get; init; }

    /// <summary>The Windows account of the computer.</summary>
    public required bool Windows { get; init; }

    /// <summary>The providers, by the name in their address: <c>microsoft</c>, <c>google</c>, <c>okta</c>.</summary>
    public required string[] Providers { get; init; }

    /// <summary>True when visitors can make an account, which they cannot before the setup.</summary>
    public required bool RegistrationOpen { get; init; }

    /// <summary>True when a forgotten password can be reset with an email.</summary>
    public required bool PasswordResetByMail { get; init; }

    /// <summary>True until the first administrator was created. Without local accounts there is no setup.</summary>
    public required bool SetupOpen { get; init; }
}
