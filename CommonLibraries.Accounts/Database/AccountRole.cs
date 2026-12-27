using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Accounts.Database;

/// <summary>A role of a user. The same role can come from several sources and stays until the last one is gone.</summary>
public class AccountRole : DbModel<AccountRole>
{
    internal const int MaxLength = 100;

    /// <summary>The account.</summary>
    public Guid AccountId { get; set; }

    /// <summary>The role, as the application names it.</summary>
    [MaxLength(MaxLength)]
    public string Role { get; set; } = "";

    /// <summary>Who gave the role.</summary>
    public AccountRoleSource Source { get; set; }

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<AccountRole> builder)
    {
        builder.HasKey(r => new { r.AccountId, r.Role, r.Source });
        builder.HasIndex(r => r.Role);
        builder.BelongsToAccount();
    }
}

/// <summary>Who gave a role. The numbers are stored.</summary>
public enum AccountRoleSource
{
    /// <summary>An administrator. A login does not change it.</summary>
    Administrator = 0,

    /// <summary>The settings.</summary>
    Settings = 1,

    /// <summary>A group of the directory.</summary>
    Directory = 2
}
