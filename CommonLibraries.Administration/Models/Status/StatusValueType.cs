namespace CommonLibraries.Administration.Models.Status;

/// <summary>The form of the value of a <see cref="StatusLine"/>.</summary>
public enum StatusValueType
{
    /// <summary>A text.</summary>
    Text,

    /// <summary>A whole number.</summary>
    Number,

    /// <summary>A time in UTC, as ISO 8601, or empty for never.</summary>
    Time,

    /// <summary>A length of time in seconds.</summary>
    Duration,

    /// <summary><c>true</c> or <c>false</c>.</summary>
    YesNo
}
