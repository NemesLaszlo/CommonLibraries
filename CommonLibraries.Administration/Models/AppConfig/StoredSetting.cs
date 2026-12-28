using System.ComponentModel.DataAnnotations;
using CommonLibraries.Administration.Database;
using CommonLibraries.Administration.Settings;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Administration.Models.AppConfig;

/// <summary>
/// A setting that an administrator changed. Settings that nobody changed have no row. Two rows are no settings: <c>Version</c> counts the
/// saves, and <c>Administration:App:Logo</c> has the key of the logo.
/// </summary>
public class StoredSetting : DbModel<StoredSetting>
{
    /// <summary>The name of the row that counts the saves. No setting has it, because their names have a colon.</summary>
    internal const string Version = "Version";

    /// <summary>The name of the row with the key of the logo. The file itself is in the store of the application.</summary>
    internal const string Logo = ApplicationSettings.Section + ":Logo";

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
