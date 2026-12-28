using System.ComponentModel.DataAnnotations;
using CommonLibraries.Administration.Database;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Administration.Models.Settings;

/// <summary>A setting that an administrator changed. Settings that nobody changed have no row.</summary>
public class StoredSetting : DbModel<StoredSetting>
{
    internal const int NameLength = 200;
    internal const int ValueLength = 2000;

    /// <summary>The full name of the setting, such as <c>Administration:App:Name</c>.</summary>
    [MaxLength(NameLength)]
    public string Name { get; set; } = "";

    /// <summary>The value as a settings file would have it, such as <c>true</c> or <c>365.00:00:00</c>.</summary>
    [MaxLength(ValueLength)]
    public string Value { get; set; } = "";

    /// <summary>When it was saved (UTC).</summary>
    public DateTime Changed { get; set; }

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<StoredSetting> builder)
    {
        builder.HasKey(s => s.Name);
        builder.IsAdministrationTable("StoredSettings");
    }
}
