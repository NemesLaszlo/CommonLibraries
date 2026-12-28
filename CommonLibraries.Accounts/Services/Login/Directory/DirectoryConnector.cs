using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Connects to the directory of the settings.</summary>
internal sealed class DirectoryConnector(IOptions<LoginSettings> options)
{
    private readonly DirectoryLoginSettings _settings = options.Value.Directory;
    private readonly Lazy<DirectoryCertificates?> _certificates = new(() => string.IsNullOrWhiteSpace(options.Value.Directory.CaCertificatesPath)
        ? null
        : new DirectoryCertificates(options.Value.Directory.CaCertificatesPath));

    /// <summary>A connection that is signed in as the service account.</summary>
    /// <exception cref="DirectoryFailureException">The directory cannot be reached or refuses the service account.</exception>
    public DirectoryConnection Open()
    {
        var connection = connect();
        try
        {
            if (connection.TryBind(_settings.User!, _settings.Password!, out var reason))
                return connection;
            throw new DirectoryFailureException("The directory refuses the service account of LoginSettings:Directory:User and " +
                $"LoginSettings:Directory:Password: {reason}", settingsAreWrong: true);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Checks a password with a login, on a connection of its own: the other one stays with the service account.
    /// </summary>
    /// <param name="distinguishedName">The entry that the service account found, never what somebody typed.</param>
    /// <param name="password">The password; not empty.</param>
    /// <param name="reason">What the directory says when it refuses.</param>
    public bool AcceptsPassword(string distinguishedName, string password, out string? reason)
    {
        using var connection = connect();
        return connection.TryBind(distinguishedName, password, out reason);
    }

    private DirectoryConnection connect() => new(_settings, _certificates.Value);
}
