using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>A comment, which anybody can add at any moment. It refers to the post and not to an account.</summary>
public class PostComment : DbModel<PostComment>
{
    public Guid Id { get; set; }

    public Guid PostId { get; set; }

    protected override void OnModelCreating(EntityTypeBuilder<PostComment> builder) =>
        builder.HasOne<Post>().WithMany().HasForeignKey(c => c.PostId).OnDelete(DeleteBehavior.Restrict);
}
