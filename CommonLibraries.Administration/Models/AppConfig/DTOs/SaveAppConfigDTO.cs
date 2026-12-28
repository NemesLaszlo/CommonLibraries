using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace CommonLibraries.Administration.Models.AppConfig.DTOs;

/// <summary>What an administrator saves. All of it is saved, or nothing.</summary>
internal sealed class SaveAppConfigDTO
{
    /// <summary>The version that the page shows. When somebody else has saved since, nothing is stored.</summary>
    [Required]
    public long? Version { get; set; }

    /// <summary>New values by the full names of the settings. Those that are not here stay.</summary>
    public Dictionary<string, JsonElement>? Values { get; set; }

    /// <summary>Settings that go back to their defaults. They go first, so one that is also in <see cref="Values"/> has the new value.</summary>
    public string[]? Reset { get; set; }

    /// <summary>True to reset all of them, also those that are unknown.</summary>
    public bool ResetAll { get; set; }
}
