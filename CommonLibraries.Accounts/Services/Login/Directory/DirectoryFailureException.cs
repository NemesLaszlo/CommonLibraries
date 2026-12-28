namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>The directory could not be asked. The message is for the log and never has a password in it.</summary>
/// <param name="message">What happened.</param>
/// <param name="settingsAreWrong">True when waiting does not help, because a setting has to change.</param>
/// <param name="inner">The cause.</param>
internal sealed class DirectoryFailureException(string message, bool settingsAreWrong = false, Exception? inner = null)
    : Exception(message, inner)
{
    public bool SettingsAreWrong { get; } = settingsAreWrong;
}
