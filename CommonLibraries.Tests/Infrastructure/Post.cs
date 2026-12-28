using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>A table of the application whose rows somebody has to delete before their account.</summary>
public class Post : DbModel<Post>
{
    public Guid Id { get; set; }

    public Guid AuthorId { get; set; }

    protected override void OnModelCreating(EntityTypeBuilder<Post> builder) =>
        builder.HasOne<Account>().WithMany().HasForeignKey(p => p.AuthorId).OnDelete(DeleteBehavior.Restrict);
}
