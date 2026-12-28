using System.ComponentModel.DataAnnotations;
using CommonLibraries.Administration.Settings;

namespace CommonLibraries.Tests.Administration.AppConfig;

/// <summary>Settings of an application, one of each type.</summary>
public class DeliverySettings : IValidatableObject
{
    public const string Section = "DeliverySettings";

    [System.ComponentModel.DataAnnotations.Range(1, 20)]
    public int PerDay { get; set; } = 6;

    public bool Express { get; set; }

    public long Volume { get; set; } = 5_000_000_000;

    [System.ComponentModel.DataAnnotations.Range(0.5, 100)]
    public decimal Price { get; set; } = 4.5m;

    [System.ComponentModel.DataAnnotations.Range(typeof(TimeSpan), "01:00:00", "30.00:00:00")]
    public TimeSpan Window { get; set; } = TimeSpan.FromDays(2);

    public DeliveryKind Kind { get; set; }

    [Required, MaxLength(10)]
    public string Carrier { get; set; } = "Post";

    [WebLink]
    public string Map { get; set; } = "";

    [AuditWithoutValues]
    public string ReportTo { get; set; } = "";

    /// <summary>Stays in the file.</summary>
    public string[] Countries { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Express && PerDay > 10)
            yield return new ValidationResult("Express delivers at most 10 a day.", [nameof(PerDay)]);
    }
}
