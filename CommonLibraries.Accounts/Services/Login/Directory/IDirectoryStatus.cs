namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>
/// Whether the company directory answers, for a status page. Always registered. It tells what logins, rechecks and the start have
/// found out, and never asks the directory itself. Each server of the application knows only its own questions.
/// </summary>
public interface IDirectoryStatus
{
    /// <summary>True when people can sign in with the directory, by <c>LoginSettings:Directory</c> or <c>LoginSettings:Windows</c>.</summary>
    bool IsEnabled { get; }

    /// <summary>The last question of this server; null when it has not asked anything yet.</summary>
    DirectoryContact? LastContact { get; }
}
