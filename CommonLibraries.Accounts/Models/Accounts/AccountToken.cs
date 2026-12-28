using System.ComponentModel.DataAnnotations;
using CommonLibraries.Accounts.Database;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Accounts.Models.Accounts;

/// <summary>The token of a link that works once.</summary>
public class AccountToken : DbModel<AccountToken>
{
    /// <summary>The SHA-256 of the token. The token itself is not in the database.</summary>
    [Key]
    [MaxLength(Sha256Hex.Length)]
    public string Hash { get; set; } = "";

    /// <summary>What the token is for.</summary>
    public AccountTokenPurpose Purpose { get; set; }

    /// <summary>The account.</summary>
    public Guid AccountId { get; set; }

    /// <summary>
    /// The comparison form of the address the token was sent to, the only one it proves. Null for a link that an
    /// administrator made, which proves none.
    /// </summary>
    [MaxLength(ComparisonForm.Length)]
    public string? EmailKey { get; set; }

    /// <summary>When the token stops working (UTC).</summary>
    public DateTime Ends { get; set; }

    /// <summary>When the token was used (UTC), or null.</summary>
    public DateTime? Used { get; set; }

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<AccountToken> builder)
    {
        builder.HasIndex(t => t.Ends);
        builder.BelongsToAccount();
        builder.FindByAccount(nameof(Purpose), nameof(EmailKey), nameof(Used));
        builder.ReadTimesAsUtc();
        builder.LeaveOutOfPopulate();
    }
}
