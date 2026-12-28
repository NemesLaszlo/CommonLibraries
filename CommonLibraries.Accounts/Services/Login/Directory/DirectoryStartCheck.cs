using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Looks up at the start what the settings name in the directory.</summary>
internal sealed class DirectoryStartCheck(IOptions<LoginSettings> options, DirectoryConnector connector, DirectoryStatus status,
    ILogger<DirectoryStartCheck> log)
{
    private readonly DirectoryLoginSettings _settings = options.Value.Directory;

    /// <summary>
    /// Stops the start when the service account cannot sign in or a name does not exist. When the directory does not answer, the
    /// log warns and the start goes on: the other logins do not need it.
    /// </summary>
    /// <exception cref="OptionsValidationException">A setting is wrong.</exception>
    public async Task RunAsync()
    {
        if (!status.IsEnabled)
            return;
        if (_settings.Encryption == DirectoryEncryption.None)
            log.LogWarning("LoginSettings:Directory:Encryption is None: passwords go to the directory without encryption, and everybody on the " +
                "way can read them");
        string[] problems;
        try
        {
            problems = await Task.Run(() => problemsOfNames().ToArray());
            status.Record(answered: true);
        }
        catch (DirectoryFailureException ex) when (ex.SettingsAreWrong)
        {
            problems = [ex.Message];
        }
        catch (DirectoryFailureException ex)
        {
            log.LogWarning(ex, "The directory could not be asked, so the names in LoginSettings:Directory were not checked. Until it answers, " +
                "nobody can sign in with it");
            status.Record(answered: false);
            return;
        }
        if (problems.Length > 0)
            throw new OptionsValidationException(LoginSettings.Section, typeof(LoginSettings), problems);
    }

    private IEnumerable<string> problemsOfNames()
    {
        using var connection = connector.Open();
        var search = new DirectorySearch(connection, _settings, DirectoryNames.Of(_settings));
        if (!search.Exists(_settings.LdapRoot!))
        {
            yield return $"LoginSettings:Directory:LdapRoot names an entry that the directory does not have: '{_settings.LdapRoot}'.";
            // Nobody would be found below it.
            yield break;
        }
        foreach (var name in _settings.FilledAdminUsers)
            if (search.PeopleNamed(name).Count != 1)
                yield return $"LoginSettings:Directory:AdminUsers has a name that is not that of exactly one person in the directory: '{name}'.";
        foreach (var permission in _settings.PermissionGroups.Keys)
            foreach (var group in _settings.GroupsOf(permission).Where(g => !search.HasGroup(g)))
                yield return $"LoginSettings:Directory:PermissionGroups:{permission} names a group that the directory does not have: '{group}'.";
    }
}
