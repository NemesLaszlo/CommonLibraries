using System.ComponentModel.DataAnnotations;
using CommonLibraries.Accounts.Database;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Accounts.Models.Accounts;

#pragma warning disable CA1711 // The suffix is from permissions of the .NET Framework, which do not exist here.
/// <summary>
/// A permission that was given to an account. What it includes has no rows, and neither has <c>Public</c>, which everybody holds. The
/// same permission can come from several sources and stays until the last one is gone.
/// </summary>
public class AccountPermission : DbModel<AccountPermission>
{
    internal const int MaxLength = 100;

    /// <summary>The account.</summary>
    public Guid AccountId { get; set; }

    /// <summary>The name of the permission. Names are stored and not numbers, so the application can order its enum as it likes.</summary>
    [MaxLength(MaxLength)]
    public string Permission { get; set; } = "";

    /// <summary>Who gave the permission.</summary>
    public AccountPermissionSource Source { get; set; }

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<AccountPermission> builder)
    {
        builder.HasKey(p => new { p.AccountId, p.Permission, p.Source });
        builder.HasIndex(p => p.Permission);
        builder.BelongsToAccount();
    }
}
