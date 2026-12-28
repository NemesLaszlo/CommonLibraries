using System.ComponentModel.DataAnnotations;
using CommonLibraries.Core.Helpers;

namespace CommonLibraries.Administration.Settings;

/// <summary>The section <c>Administration:LogFiles</c>. Changes need a restart, because the log starts before everything else.</summary>
internal class LogFileSettings : IValidatableObject
{
    public const string Section = ServerSettings.Section + ":LogFiles";

    private const long SmallestFile = 1024;

    /// <summary>True (default) to write the log into files too.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The folder of the files. Empty by default: the one that the application gives to <c>AddAdministration</c>.</summary>
    public string Folder { get; set; } = "";

    /// <summary>How long a file is kept: a day to 10 years, 14 days by default.</summary>
    [Range(typeof(TimeSpan), "1.00:00:00", "3650.00:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan KeepFor { get; set; } = TimeSpan.FromDays(14);

    /// <summary>A day gets another file when one is larger than this; 50 MB by default. Written as <c>50mb</c>, at least <c>1kb</c>.</summary>
    [Required]
    public string MaxFileSize { get; set; } = "50mb";

    /// <summary>The most files of this server, 30 by default. The oldest go first.</summary>
    [Range(1, 10_000)]
    public int MaxFiles { get; set; } = 30;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        string? problem = null;
        try
        {
            if (SizeHelper.GetSize(MaxFileSize) < SmallestFile)
                problem = "A file needs at least 1kb.";
        }
        catch (FormatException ex)
        {
            problem = ex.Message;
        }
        if (problem != null)
            yield return new ValidationResult(problem, [nameof(MaxFileSize)]);
    }
}
