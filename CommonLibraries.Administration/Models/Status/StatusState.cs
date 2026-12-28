namespace CommonLibraries.Administration.Models.Status;

/// <summary>Whether the value of a <see cref="StatusLine"/> is good.</summary>
public enum StatusState
{
    /// <summary>It only informs.</summary>
    None,

    /// <summary>All is well.</summary>
    Ok,

    /// <summary>Somebody should look at it.</summary>
    Warning,

    /// <summary>It does not work.</summary>
    Error
}
