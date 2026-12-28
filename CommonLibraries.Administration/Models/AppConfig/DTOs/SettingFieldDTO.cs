namespace CommonLibraries.Administration.Models.AppConfig.DTOs;

/// <summary>A setting on the app configuration page. The page has the label for its name.</summary>
internal sealed class SettingFieldDTO
{
    /// <summary>The full name, such as <c>Administration:App:Name</c>.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// <c>YesNo</c>, <c>Number</c>, <c>Decimal</c>, <c>Text</c>, <c>Duration</c> or <c>Choice</c>. The values are true or false, numbers
    /// or texts; a duration is a number of seconds.
    /// </summary>
    public required string Type { get; init; }

    /// <summary>The value that counts.</summary>
    public object? Value { get; init; }

    /// <summary>The value of the file or the environment, which counts after a reset.</summary>
    public object? Default { get; init; }

    /// <summary>True when an administrator saved a value.</summary>
    public bool Stored { get; init; }

    /// <summary>Why the saved value does not count, as a sentence. Null when it does, or when there is none.</summary>
    public string? Ignored { get; init; }

    /// <summary>True when the audit says only that it changed.</summary>
    public bool WithoutValues { get; init; }

    /// <summary>The smallest value, or null.</summary>
    public object? Min { get; init; }

    /// <summary>The largest value, or null.</summary>
    public object? Max { get; init; }

    /// <summary>The most characters of a text; null for everything else.</summary>
    public int? MaxLength { get; init; }

    /// <summary>True for a text that may not be empty.</summary>
    public bool Required { get; init; }

    /// <summary>The names to choose from; null when it is not a choice.</summary>
    public string[]? Choices { get; init; }
}
