using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Accounts.Database;

/// <summary>A user.</summary>
public class Account : DbModel<Account>
{
    /// <summary>The id. It never changes, so the application's own tables can refer to it.</summary>
    public Guid Id { get; set; }

    /// <summary>Where the user comes from.</summary>
    public AccountSource Source { get; set; }

    /// <summary>The name to sign in with, as it was typed.</summary>
    [MaxLength(256)]
    public string UserName { get; set; } = "";

    /// <summary>The comparison form of <see cref="UserName"/>. Two accounts never have the same.</summary>
    [MaxLength(ComparisonForm.Length)]
    public string UserNameKey { get; set; } = "";

    /// <summary>The email address, as it was typed. Several accounts can have the same until one confirms it.</summary>
    [MaxLength(254)]
    public string? Email { get; set; }

    /// <summary>The comparison form of <see cref="Email"/>, to find accounts by their address.</summary>
    [MaxLength(ComparisonForm.Length)]
    public string? EmailKey { get; set; }

    /// <summary>The comparison form of the confirmed address, or null. Two accounts never have the same.</summary>
    [MaxLength(ComparisonForm.Length)]
    public string? ReservedEmailKey { get; set; }

    /// <summary>The name to show.</summary>
    [MaxLength(256)]
    public string DisplayName { get; set; } = "";

    /// <summary>The hash of the password, or null when the user has none here.</summary>
    [MaxLength(500)]
    public string? PasswordHash { get; set; }

    /// <summary>True when the user may not sign in.</summary>
    public bool Disabled { get; set; }

    /// <summary>When the directory last answered for this user (UTC).</summary>
    public DateTime? LastDirectoryCheck { get; set; }

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<Account> builder)
    {
        builder.HasIndex(a => a.UserNameKey).IsUnique();
        builder.HasIndex(a => a.ReservedEmailKey).IsUnique();
        builder.HasIndex(a => a.EmailKey);
        builder.ReadTimesAsUtc();
    }
}

/// <summary>Where a user comes from. The numbers are stored.</summary>
public enum AccountSource
{
    /// <summary>Registered in the application.</summary>
    Local = 0,

    /// <summary>From the LDAP server or Active Directory.</summary>
    Directory = 1,

    /// <summary>From a provider such as Google.</summary>
    OAuth = 2
}
