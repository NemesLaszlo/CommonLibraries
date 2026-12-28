namespace CommonLibraries.Administration.Models.Audit;

/// <summary>
/// A field that changed, for an entry of the audit. A value is null, a text, a number, a truth value, a time, an id or a value of an enum.
/// A text of more than 500 characters is cut.
/// </summary>
/// <param name="Field">The name of the field.</param>
/// <param name="Old">The value before, or null when there was none.</param>
/// <param name="New">The value now, or null when there is none any more.</param>
public sealed record AuditChange(string Field, object? Old, object? New)
{
    /// <summary>False when the entry says only that the field changed.</summary>
    public bool HasValues { get; private init; } = true;

    /// <summary>For a field whose values nobody should read in the audit, such as an email address.</summary>
    public static AuditChange WithoutValues(string field) => new(field, null, null) { HasValues = false };
}
