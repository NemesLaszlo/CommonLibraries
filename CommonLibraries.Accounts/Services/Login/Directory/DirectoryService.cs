using System.DirectoryServices.Protocols;
using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Asks the LDAP server or Active Directory of the settings.</summary>
internal sealed class DirectoryService(IOptions<LoginSettings> options, DirectoryConnector connector, AppPermissions permissions,
    TimeProvider clock, DirectoryStatus status, ILogger<DirectoryService> log) : IDirectoryService, IDisposable
{
    /// <summary>
    /// So many questions at once. Each holds a thread while it waits, and when the directory hangs, all logins and rechecks wait.
    /// </summary>
    private const int MostAtOnce = 32;

    private readonly DirectoryLoginSettings _settings = options.Value.Directory;
    private readonly DirectoryNames _names = DirectoryNames.Of(options.Value.Directory);
    private readonly HashSet<string> _administrators = [.. options.Value.Directory.FilledAdminUsers.Select(ComparisonForm.Of)];
    private readonly SemaphoreSlim _places = new(MostAtOnce);

    public Task<DirectoryResult> SignInAsync(string userName, string password, CancellationToken cancelToken = default)
    {
        if (string.IsNullOrWhiteSpace(userName))
            return Task.FromResult(new DirectoryResult(DirectoryAnswer.NotFound));
        // The connection refuses them too; here it is an answer.
        if (password.Length == 0 || password.Contains('\0'))
            return Task.FromResult(new DirectoryResult(DirectoryAnswer.WrongPassword));
        return ask(search => signIn(search, userName, password), cancelToken);
    }

    public Task<DirectoryResult> FindAsync(string id, CancellationToken cancelToken = default) =>
        ask(search => search.PersonWithId(id) is { } person ? resultFor(search, person) : new DirectoryResult(DirectoryAnswer.NotFound), cancelToken);

    public void Dispose() => _places.Dispose();

    private DirectoryResult signIn(DirectorySearch search, string userName, string password)
    {
        var people = search.PeopleNamed(userName);
        if (people.Count > 1)
            log.LogWarning("The directory has several people with the login name {UserName}, so none of them can sign in",
                people[0].TextOf(_names.UserName));
        if (people is not [var person])
            return new DirectoryResult(DirectoryAnswer.NotFound);
        if (isDisabled(person))
            return new DirectoryResult(DirectoryAnswer.Disabled);
        if (connector.AcceptsPassword(person.DistinguishedName, password, out var reason))
            return resultFor(search, person);
        log.LogInformation("The directory refuses the password of {UserName}: {Reason}", person.TextOf(_names.UserName), reason);
        return new DirectoryResult(DirectoryAnswer.WrongPassword);
    }

    private DirectoryResult resultFor(DirectorySearch search, SearchResultEntry person) => isDisabled(person)
        ? new DirectoryResult(DirectoryAnswer.Disabled)
        : new DirectoryResult(DirectoryAnswer.Found, new DirectoryUser(_names.IdOf(person)!, person.TextOf(_names.UserName)!,
            person.TextOf(_names.DisplayName), person.TextOf(_names.Email), permissionsOf(search, person)));

    private bool isDisabled(SearchResultEntry person)
    {
        if (_names.MissingFrom(person) is { } missing)
            throw new DirectoryFailureException($"The directory does not show {missing} of {person.DistinguishedName}. The service account of " +
                "LoginSettings:Directory:User may not read it, or LoginSettings:Directory:Names has another name for it.", settingsAreWrong: true);
        return _names.IsDisabled(person, clock.GetUtcNow());
    }

    private List<DirectoryPermission> permissionsOf(DirectorySearch search, SearchResultEntry person)
    {
        var groupsOf = permissions.All.ToDictionary(p => p, p => _settings.GroupsOf(p).ToArray());
        var groups = search.GroupsOf(person, groupsOf.Values.SelectMany(g => g).ToHashSet());
        var found = groupsOf.Where(p => p.Value.Any(groups.Contains))
            .Select(p => new DirectoryPermission(p.Key, AccountPermissionSource.Directory)).ToList();
        if (person.TextsOf(_names.UserName).Any(n => _administrators.Contains(ComparisonForm.Of(n))))
            found.Add(new DirectoryPermission(AppPermissions.SuperAdmin, AccountPermissionSource.Settings));
        return found;
    }

    private async Task<DirectoryResult> ask(Func<DirectorySearch, DirectoryResult> question, CancellationToken cancelToken)
    {
        // The libraries have timeouts of their own, but Windows waits 30 seconds for a server that accepts a connection and says nothing.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancelToken);
        limit.CancelAfter(_settings.Timeout);
        try
        {
            await _places.WaitAsync(limit.Token);
            // A thread of its own: the libraries block, and threads of the pool are needed for all other requests.
            var result = await Task.Factory.StartNew(() => answer(question), CancellationToken.None, TaskCreationOptions.LongRunning,
                TaskScheduler.Default).WaitAsync(limit.Token);
            status.Record(result.Answer != DirectoryAnswer.NoAnswer);
            return result;
        }
        catch (OperationCanceledException) when (!cancelToken.IsCancellationRequested)
        {
            log.LogWarning("The directory did not answer within {Timeout}", _settings.Timeout);
            status.Record(answered: false);
            return new DirectoryResult(DirectoryAnswer.NoAnswer);
        }
    }

    /// <summary>Takes a place until the directory has answered, also when nobody waits for that any more.</summary>
    private DirectoryResult answer(Func<DirectorySearch, DirectoryResult> question)
    {
        try
        {
            using var connection = connector.Open();
            return question(new DirectorySearch(connection, _settings, _names));
        }
        catch (DirectoryFailureException ex)
        {
            log.Log(ex.SettingsAreWrong ? LogLevel.Error : LogLevel.Warning, ex, "The directory could not be asked");
            return new DirectoryResult(DirectoryAnswer.NoAnswer);
        }
        finally
        {
            _places.Release();
        }
    }
}
