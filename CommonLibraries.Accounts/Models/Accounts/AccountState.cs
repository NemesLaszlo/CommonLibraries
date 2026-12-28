using System.ComponentModel.DataAnnotations;
using CommonLibraries.Accounts.Database;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Accounts.Models.Accounts;

/// <summary>A fact about all accounts together. The names are fixed, so of two servers only one can add a row.</summary>
public class AccountState : DbModel<AccountState>
{
    /// <summary>This row exists once the first administrator was created.</summary>
    internal const string SetupDone = "setup-done";

    /// <summary>Whoever changes administrators updates this row first, so two servers do it one after the other.</summary>
    internal const string Administrators = "administrators";

    /// <summary>Which fact it is.</summary>
    [Key]
    [MaxLength(50)]
    public string Name { get; set; } = "";

    /// <summary>When the row was last written (UTC).</summary>
    public DateTime Changed { get; set; }

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<AccountState> builder)
    {
        builder.ReadTimesAsUtc();
        builder.LeaveOutOfPopulate();
    }
}
