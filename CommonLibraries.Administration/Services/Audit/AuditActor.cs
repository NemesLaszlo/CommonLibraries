namespace CommonLibraries.Administration.Services.Audit;

/// <summary>Who did something, when it is not the signed-in user of the request.</summary>
public sealed class AuditActor
{
    private AuditActor(Guid? accountId, string? name) => (AccountId, Name) = (accountId, name);

    /// <summary>Nobody in person: a job, or the command line.</summary>
    public static AuditActor Nobody { get; } = new(null, null);

    /// <summary>The account, or null.</summary>
    public Guid? AccountId { get; }

    /// <summary>The name of a service, or null.</summary>
    public string? Name { get; }

    /// <summary>A service, such as the one that reports payments. Never the name of a person: it would stay when the account is deleted.</summary>
    public static AuditActor Named(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new AuditActor(null, name);
    }

    /// <summary>A person, where the library cannot see who is signed in, such as in a method of a SignalR hub.</summary>
    public static AuditActor Account(Guid accountId) => new(accountId, null);
}
