namespace CommonLibraries.Accounts;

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

/// <summary>How a question to the directory ended.</summary>
/// <param name="Time">When it ended.</param>
/// <param name="Answered">
/// True when the directory answered, also when it refused a password or did not know the person. False when it could not be
/// reached, did not answer in time, or could not be used, for example because it refuses the service account. The log tells why.
/// </param>
public sealed record DirectoryContact(DateTimeOffset Time, bool Answered);
