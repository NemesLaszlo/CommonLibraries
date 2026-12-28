using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Accounts.Models.Sessions;

/// <summary>A key of ASP.NET Core's Data Protection, so all servers read each other's cookies.</summary>
public class AccountProtectionKey : DbModel<AccountProtectionKey>
{
    /// <summary>The name of the key.</summary>
    [MaxLength(100)]
    public string Id { get; set; } = "";

    /// <summary>The key, as Data Protection writes it.</summary>
    public string Xml { get; set; } = "";

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<AccountProtectionKey> builder) => builder.LeaveOutOfPopulate();
}
