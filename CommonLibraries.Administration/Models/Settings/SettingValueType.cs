namespace CommonLibraries.Administration.Models.Settings;

/// <summary>What kind of value a setting of the settings page has, and so how the page shows it.</summary>
internal enum SettingValueType
{
    /// <summary>True or false.</summary>
    YesNo,

    /// <summary>A whole number.</summary>
    Number,

    /// <summary>A number that may have decimal places.</summary>
    Decimal,

    /// <summary>A text.</summary>
    Text,

    /// <summary>A duration, as a number of seconds.</summary>
    Duration,

    /// <summary>One of several names.</summary>
    Choice
}
