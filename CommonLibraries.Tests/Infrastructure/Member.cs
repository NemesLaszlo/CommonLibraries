using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>A table of the application whose rows need an account.</summary>
public class Member : DbModel<Member>
{
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    public string City { get; set; } = "";

    protected override void OnModelCreating(EntityTypeBuilder<Member> builder) =>
        builder.HasOne<Account>().WithMany().HasForeignKey(m => m.AccountId).OnDelete(DeleteBehavior.Cascade);
}
