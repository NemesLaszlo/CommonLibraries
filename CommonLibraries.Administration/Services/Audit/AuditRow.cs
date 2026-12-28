namespace CommonLibraries.Administration.Services.Audit;

/// <summary>An entry with the names that its accounts have now.</summary>
internal sealed record AuditRow(Guid Id, DateTime At, string Kind, Guid? ActorId, string? ActorName, Guid? AccountId, string? AccountName,
    string? Target, string Server, string? RequestId, string? Changes);
