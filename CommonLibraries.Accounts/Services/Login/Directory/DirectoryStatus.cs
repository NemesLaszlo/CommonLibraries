using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Keeps how the last question to the directory ended.</summary>
internal sealed class DirectoryStatus(IOptions<LoginSettings> options, TimeProvider clock) : IDirectoryStatus
{
    // One object for the time and the answer, so nobody reads the time of one question with the answer of another.
    private volatile DirectoryContact? _lastContact;

    // Windows login finds its users in the directory too.
    public bool IsEnabled => options.Value.Directory.Enabled || options.Value.Windows.Enabled;

    public DirectoryContact? LastContact => _lastContact;

    public void Record(bool answered) => _lastContact = new DirectoryContact(clock.GetUtcNow(), answered);
}
