using System.ComponentModel.DataAnnotations;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Accounts.Models.Sessions;

/// <summary>A browser in which a user is signed in.</summary>
public class AccountSession : DbModel<AccountSession>
{
    /// <summary>The id, which the user's list of sessions shows. It opens nothing.</summary>
    public Guid Id { get; set; }

    /// <summary>The SHA-256 of the secret in the cookie. The secret itself is not in the database.</summary>
    [MaxLength(Sha256Hex.Length)]
    public string SecretHash { get; set; } = "";

    /// <summary>The account.</summary>
    public Guid AccountId { get; set; }

    /// <summary>The browser and the system, such as "Chrome on Windows", or null when they are not known.</summary>
    [MaxLength(DeviceName.MaxLength)]
    public string? Device { get; set; }

    /// <summary>When the user signed in (UTC).</summary>
    public DateTime Created { get; set; }

    /// <summary>When the session was last used (UTC), not to the second.</summary>
    public DateTime LastSeen { get; set; }

    /// <summary>When the session ends by itself (UTC).</summary>
    public DateTime Ends { get; set; }

    /// <summary>True when each use moves the end. False when the session ends then in any case.</summary>
    public bool Slides { get; set; }

    /// <summary>When somebody ended the session (UTC), or null.</summary>
    public DateTime? Revoked { get; set; }

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<AccountSession> builder)
    {
        builder.HasIndex(s => s.SecretHash).IsUnique();
        builder.HasIndex(s => s.Ends);
        builder.BelongsToAccount();
        builder.FindByAccount(nameof(Revoked), nameof(Ends));
        builder.ReadTimesAsUtc();
        builder.LeaveOutOfPopulate();
    }
}
