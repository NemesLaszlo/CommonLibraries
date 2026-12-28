using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Administration.Models.LogFiles.DTOs;

/// <summary>Which log files to download: those with these names, or all that fit the filter.</summary>
internal sealed class LogDownloadDTO : LogFileFilterDTO, IValidatableObject
{
    /// <summary>The names, at most 100.</summary>
    [MaxLength(100)]
    public string[] Names { get; set; } = [];

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var hasFilter = Server != null || From != null || To != null;
        if (Names.Length > 0 == hasFilter)
            yield return new ValidationResult("Give either names, or a server or a time.", [nameof(Names)]);
    }
}
