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
    private readonly string _windowsDomain = options.Value.Windows.Domain?.Trim() ?? "";
    private readonly SemaphoreSlim _places = new(MostAtOnce);

    public async Task<DirectoryResult> SignInAsync(string userName, string password, CancellationToken cancelToken = default)
    {
        if (string.IsNullOrWhiteSpace(userName))
            return new DirectoryResult(DirectoryAnswer.NotFound);
        // The connection refuses them too; here it is an answer.
        if (password.Length == 0 || password.Contains('\0'))
            return new DirectoryResult(DirectoryAnswer.WrongPassword);
        var once = new PasswordPermit();
        var result = await ask(search => signIn(search, userName, password, once), cancelToken);
        return result.Answer == DirectoryAnswer.NoAnswer ? result with { MayHavePassword = !once.Withdraw() } : result;
    }

    public Task<DirectoryResult> FindAsync(string id, CancellationToken cancelToken = default) =>
        ask(search => search.PersonWithId(id) is { } person ? resultFor(search, person) : new DirectoryResult(DirectoryAnswer.NotFound), cancelToken);

    public Task<DirectoryResult> FindBySidAsync(string sid, CancellationToken cancelToken = default) =>
        ask(search => windowsUser(search, search.PersonWithSid(sid)), cancelToken);

    public Task<DirectoryResult> FindByPrincipalAsync(string principal, CancellationToken cancelToken = default) =>
        // A name with a / is that of a service.
        principal.Split('@') is [{ Length: > 0 } name, var realm] && name.IndexOfAny(['/', '\\']) < 0 && DomainName.IsSame(realm, _windowsDomain)
            ? ask(search => windowsUser(search, onlyOneWithPrincipal(search, name)), cancelToken)
            : Task.FromResult(new DirectoryResult(DirectoryAnswer.NotFound));

    public void Dispose() => _places.Dispose();

    private DirectoryResult signIn(DirectorySearch search, string userName, string password, PasswordPermit once)
    {
        var people = search.PeopleNamed(userName);
        if (people.Count > 1)
            log.LogWarning("The directory has several people with the login name {UserName}, so none of them can sign in",
                people[0].TextOf(_names.UserName));
        if (people is not [var person])
            return new DirectoryResult(DirectoryAnswer.NotFound);
        if (isDisabled(person))
            return new DirectoryResult(DirectoryAnswer.Disabled);
        if (!once.Use())
            return new DirectoryResult(DirectoryAnswer.NoAnswer);
        if (connector.AcceptsPassword(person.DistinguishedName, password, out var reason))
            return resultFor(search, person);
        log.LogInformation("The directory refuses the password of {UserName}: {Reason}", person.TextOf(_names.UserName), reason);
        return new DirectoryResult(DirectoryAnswer.WrongPassword) { PersonId = _names.IdOf(person) };
    }

    // Below LdapRoot can be several domains, when Port is that of a global catalog.
    private DirectoryResult windowsUser(DirectorySearch search, SearchResultEntry? person) =>
        person != null && DomainName.IsSame(DomainName.Of(person.DistinguishedName), _windowsDomain)
            ? resultFor(search, person)
            : new DirectoryResult(DirectoryAnswer.NotFound);

    /// <summary>
    /// A ticket has only a name in it. Somebody else could have got it, with an entry that has this name as its principal name. So the name
    /// counts only when it can mean nobody else.
    /// </summary>
    private SearchResultEntry? onlyOneWithPrincipal(DirectorySearch search, string name)
    {
        var entries = search.EntriesWithPrincipal(name, _windowsDomain);
        if (entries.Count > 1)
            log.LogWarning("Several entries of the directory have the name {Name} as sAMAccountName or userPrincipalName, so none of them can sign " +
                "in with a Windows account. Find out who gave it to the second one: it lets one person look like the other", name);
        // Without an id the entry stays as it is, and the check for missing attributes tells what is wrong.
        return entries is not [var only] ? null : _names.IdOf(only) is { } id ? search.PersonWithId(id) : only;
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
        var named = groupsOf.Values.SelectMany(g => g).ToHashSet();
        var userName = person.TextOf(_names.UserName)!;
        var groups = search.GroupsOf(person, named.Count > 0 && _names.HasMembersByName && isOnlyNameOf(search, userName, person) ? userName : null, named);
        var found = groupsOf.Where(p => p.Value.Any(groups.Contains))
            .Select(p => new DirectoryPermission(p.Key, AccountPermissionSource.Directory)).ToList();
        var own = person.TextsOf(_names.UserName).Select(ComparisonForm.Of).ToHashSet();
        if (_settings.FilledAdminUsers.Any(name => own.Contains(ComparisonForm.Of(name)) && isOnlyNameOf(search, name, person)))
            found.Add(new DirectoryPermission(AppPermissions.SuperAdmin, AccountPermissionSource.Settings));
        return found;
    }

    /// <summary>
    /// False, with a warning, when somebody else has this login name of the person too. In LDAP an entry can have several, and people who
    /// may write their own entry could add that of an administrator.
    /// </summary>
    private bool isOnlyNameOf(DirectorySearch search, string userName, SearchResultEntry person)
    {
        if (search.IsOnlyNameOf(userName, person))
            return true;
        log.LogWarning("{Person} has the login name {UserName}, but is not the only one in the directory. So this person does not get what " +
            "LoginSettings:Directory:AdminUsers or a group in LoginSettings:Directory:PermissionGroups gives to the name. Find out who added it to an entry",
            person.DistinguishedName, userName);
        return false;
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

    /// <summary>
    /// Lets the password go to the directory, until nobody waits for the answer any more. The directory counts wrong passwords and
    /// locks people, so none may arrive after the login was told that none has.
    /// </summary>
    private sealed class PasswordPermit
    {
        private int _isGone;

        /// <summary>True when the password may be sent now.</summary>
        public bool Use() => Interlocked.Exchange(ref _isGone, 1) == 0;

        /// <summary>True when the password was not sent, and will not be.</summary>
        public bool Withdraw() => Use();
    }
}
