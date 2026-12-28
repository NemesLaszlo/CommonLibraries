using System.ComponentModel.DataAnnotations;
using CommonLibraries.Administration.Database;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Administration.Models.Audit;

/// <summary>
/// Something that somebody did. People are here by the id of their account only, so nobody's name is left when an account is deleted.
/// </summary>
public class AuditEntry : DbModel<AuditEntry>
{
    internal const int KindLength = 100;
    internal const int ActorNameLength = 100;
    internal const int TargetLength = 200;
    internal const int ServerLength = 64;
    internal const int RequestIdLength = 64;

    /// <summary>The id.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>When it happened (UTC).</summary>
    public DateTime At { get; set; }

    /// <summary>What happened: the name of a value of an enum, such as <c>AccountDisabled</c>.</summary>
    [MaxLength(KindLength)]
    public string Kind { get; set; } = "";

    /// <summary>The account that did it, or null when nobody was signed in.</summary>
    public Guid? ActorId { get; set; }

    /// <summary>Who did it when it was not a person, such as the name of a payment service.</summary>
    [MaxLength(ActorNameLength)]
    public string? ActorName { get; set; }

    /// <summary>The account it is about.</summary>
    public Guid? AccountId { get; set; }

    /// <summary>What else it is about, as a kind and an id, such as <c>Order 10042</c>.</summary>
    [MaxLength(TargetLength)]
    public string? Target { get; set; }

    /// <summary>The server that wrote the entry.</summary>
    [MaxLength(ServerLength)]
    public string Server { get; set; } = "";

    /// <summary>The id of the request, which its lines in the log have too. Null outside a request.</summary>
    [MaxLength(RequestIdLength)]
    public string? RequestId { get; set; }

    /// <summary>The fields that changed, as JSON.</summary>
    public string? Changes { get; set; }

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasIndex(e => e.At);
        builder.HasIndex(e => new { e.Kind, e.At });
        builder.HasIndex(e => new { e.ActorId, e.At });
        builder.HasIndex(e => new { e.AccountId, e.At });
        builder.IsAdministrationTable("AuditEntries");
    }
}
