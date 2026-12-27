using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Accounts.Database;

/// <summary>
/// Something that has a limit, one row for each time. The limits count rows, so two attempts at the same moment both count, on
/// every server.
/// </summary>
public class AccountAttempt : DbModel<AccountAttempt>
{
    /// <summary>The id.</summary>
    public Guid Id { get; set; }

    /// <summary>What was tried.</summary>
    public AccountAttemptKind Kind { get; set; }

    /// <summary>The comparison form of the name or email that was given, also when no account has it; null when there was none.</summary>
    [MaxLength(ComparisonForm.Length)]
    public string? NameKey { get; set; }

    /// <summary>The hash of the client: its address, or for IPv6 the /48 network. Null when it has none.</summary>
    [MaxLength(ComparisonForm.Length)]
    public string? ClientHash { get; set; }

    /// <summary>When it was (UTC).</summary>
    public DateTime At { get; set; }

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<AccountAttempt> builder)
    {
        builder.HasIndex(a => new { a.Kind, a.NameKey, a.At });
        builder.HasIndex(a => new { a.Kind, a.ClientHash, a.At });
        builder.HasIndex(a => a.At);
        builder.ReadTimesAsUtc();
        builder.LeaveOutOfPopulate();
    }
}

/// <summary>What was tried. The numbers are stored.</summary>
public enum AccountAttemptKind
{
    /// <summary>A login to a local account that failed.</summary>
    LocalLogin = 0,

    /// <summary>A login to the directory that failed.</summary>
    DirectoryLogin = 1,

    /// <summary>A registration.</summary>
    Registration = 2,

    /// <summary>A request for a new password.</summary>
    PasswordReset = 3,

    /// <summary>A request to confirm an email address.</summary>
    EmailConfirmation = 4
}
