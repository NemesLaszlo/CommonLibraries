using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>A row that keeps the id of its account.</summary>
public class AuditLine : DbModel<AuditLine>
{
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    public string Text { get; set; } = "";

    protected override void OnModelCreating(EntityTypeBuilder<AuditLine> builder) => builder.Property(l => l.AccountId).KeepsDeletedAccount();
}
