namespace CommonLibraries.Administration.Models.Audit.DTOs;

/// <summary>An entry in the list of the audit.</summary>
internal class AuditItemDTO
{
    public Guid Id { get; set; }

    public DateTime At { get; set; }

    public string Kind { get; set; } = "";

    /// <summary>The account that did it, or null when it was a service or nobody in person.</summary>
    public Guid? ActorId { get; set; }

    /// <summary>The user name of this account, or the name of a service. Null when the account was deleted.</summary>
    public string? ActorName { get; set; }

    /// <summary>The account it is about.</summary>
    public Guid? AccountId { get; set; }

    /// <summary>The user name of this account. Null when it was deleted.</summary>
    public string? AccountName { get; set; }

    /// <summary>What else it is about.</summary>
    public string? Target { get; set; }
}
