using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Looks up at the start what the settings name in the directory.</summary>
internal sealed class DirectoryStartCheck(IOptions<LoginSettings> options, DirectoryConnector connector, DirectoryStatus status,
    IServiceScopeFactory scopes, ILogger<DirectoryStartCheck> log)
{
    private readonly DirectoryLoginSettings _settings = options.Value.Directory;

    /// <summary>
    /// Stops the start when the service account cannot sign in or a group does not exist. A name in <c>AdminUsers</c> that nobody has
    /// stops it only when nobody could become an administrator then: people leave, and the application has to go on. When the directory
    /// does not answer, the log warns and the start goes on: the other logins do not need it.
    /// </summary>
    /// <exception cref="OptionsValidationException">A setting is wrong.</exception>
    public async Task RunAsync(CancellationToken cancelToken = default)
    {
        if (!status.IsEnabled)
            return;
        if (_settings.Encryption == DirectoryEncryption.None)
            log.LogWarning("LoginSettings:Directory:Encryption is None: passwords go to the directory without encryption, and everybody on the " +
                "way can read them");
        string[] problems, unknown;
        try
        {
            (problems, unknown) = await Task.Run(lookUp, cancelToken);
            status.Record(answered: true);
        }
        catch (DirectoryFailureException ex) when (ex.SettingsAreWrong)
        {
            (problems, unknown) = ([ex.Message], []);
        }
        catch (DirectoryFailureException ex)
        {
            log.LogWarning(ex, "The directory could not be asked, so the names in LoginSettings:Directory were not checked. Until it answers, " +
                "nobody can sign in with it");
            status.Record(answered: false);
            return;
        }
        if (unknown.Length > 0 && !await canHaveAdministratorAsync(unknown.Length, cancelToken))
            problems = [.. problems, .. unknown.Select(name =>
                $"LoginSettings:Directory:AdminUsers has a name that is not that of exactly one person in the directory: '{name}'. " +
                "Nobody could become an administrator.")];
        if (problems.Length > 0)
            throw new OptionsValidationException(LoginSettings.Section, typeof(LoginSettings), problems);
        foreach (var name in unknown)
            log.LogWarning("LoginSettings:Directory:AdminUsers has a name that is not that of exactly one person in the directory: '{UserName}'. " +
                "Remove it when the person has left: whoever gets this name in the directory would be an administrator", name);
    }

    /// <summary>What is wrong in the settings, and the administrators whom the directory does not know.</summary>
    private (string[] Problems, string[] Unknown) lookUp()
    {
        using var connection = connector.Open();
        var search = new DirectorySearch(connection, _settings, DirectoryNames.Of(_settings));
        // Nobody would be found below it.
        if (!search.Exists(_settings.LdapRoot!))
            return ([$"LoginSettings:Directory:LdapRoot names an entry that the directory does not have: '{_settings.LdapRoot}'."], []);
        var problems = _settings.PermissionGroups.Keys.SelectMany(p => _settings.GroupsOf(p).Where(g => !search.HasGroup(g))
            .Select(g => $"LoginSettings:Directory:PermissionGroups:{p} names a group that the directory does not have: '{g}'."));
        return ([.. problems], [.. _settings.FilledAdminUsers.Where(name => search.PersonNamed(name) == null)]);
    }

    /// <summary>True when there has been an administrator, or somebody can still become the first one.</summary>
    private async Task<bool> canHaveAdministratorAsync(int unknown, CancellationToken cancelToken)
    {
        var login = options.Value;
        // Nobody of a provider becomes the first administrator, because the settings name some of the directory.
        if (login.Local.Enabled || _settings.GroupsOf(AppPermissions.SuperAdmin).Any()
            || _settings.FilledAdminUsers.Count() > unknown)
            return true;
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IAccountCreationService>().IsSetupDoneAsync(cancelToken);
    }
}
