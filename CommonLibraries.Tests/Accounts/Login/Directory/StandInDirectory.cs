using System.Collections.Concurrent;
using CommonLibraries.Accounts.Services.Login.Directory;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

/// <summary>Answers in place of a directory, so a test can change its people at once and count the questions.</summary>
internal sealed class StandInDirectory : IDirectoryService
{
    public const string Password = "correct horse";

    private readonly ConcurrentDictionary<string, DirectoryUser> _people = new();
    private int _questions;

    /// <summary>Who is disabled, by id.</summary>
    public ConcurrentDictionary<string, bool> Disabled { get; } = new();

    /// <summary>The ids of people by the security identifier or the Kerberos name of their Windows account.</summary>
    public ConcurrentDictionary<string, string> WindowsAccounts { get; } = new();

    /// <summary>What it answers to everything, for example that it is away.</summary>
    public DirectoryResult? Always { get; set; }

    /// <summary>Holds back each answer until it is done.</summary>
    public Task Wait { get; set; } = Task.CompletedTask;

    /// <summary>Happens before it answers a login, for example that time goes by.</summary>
    public Action<DirectoryAnswer> Answering { get; set; } = _ => { };

    /// <summary>How often it was asked about somebody who has signed in before.</summary>
    public int Questions => _questions;

    /// <summary>Adds somebody, or changes who has this id.</summary>
    public void Set(string id, string userName, string? email = null, string? displayName = null, params DirectoryPermission[] permissions) =>
        _people[id] = new DirectoryUser(id, userName, displayName, email, permissions);

    public void Remove(string id) => _people.TryRemove(id, out _);

    public async Task<DirectoryResult> SignInAsync(string userName, string password, CancellationToken cancelToken = default)
    {
        await Wait;
        var result = Always ?? resultOf(userName, password);
        Answering(result.Answer);
        return result;
    }

    public async Task<DirectoryResult> FindAsync(string id, CancellationToken cancelToken = default)
    {
        Interlocked.Increment(ref _questions);
        await Wait;
        return answerFor(id);
    }

    public Task<DirectoryResult> FindBySidAsync(string sid, CancellationToken cancelToken = default) =>
        Task.FromResult(answerFor(WindowsAccounts.GetValueOrDefault(sid, "")));

    public Task<DirectoryResult> FindByPrincipalAsync(string principal, CancellationToken cancelToken = default) => FindBySidAsync(principal, cancelToken);

    private DirectoryResult resultOf(string userName, string password)
    {
        var person = _people.Values.SingleOrDefault(p => ComparisonForm.Of(p.UserName) == ComparisonForm.Of(userName));
        if (person == null || Disabled.ContainsKey(person.Id))
            return new DirectoryResult(person == null ? DirectoryAnswer.NotFound : DirectoryAnswer.Disabled);
        return password == Password
            ? new DirectoryResult(DirectoryAnswer.Found, person)
            : new DirectoryResult(DirectoryAnswer.WrongPassword) { PersonId = person.Id };
    }

    private DirectoryResult answerFor(string id)
    {
        if (Always != null)
            return Always;
        if (!_people.TryGetValue(id, out var person))
            return new DirectoryResult(DirectoryAnswer.NotFound);
        return Disabled.ContainsKey(id) ? new DirectoryResult(DirectoryAnswer.Disabled) : new DirectoryResult(DirectoryAnswer.Found, person);
    }
}
