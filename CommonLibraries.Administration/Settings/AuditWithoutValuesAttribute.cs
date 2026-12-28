namespace CommonLibraries.Administration.Settings;

/// <summary>
/// For a setting of the app configuration page, such as an email address: the audit says that somebody changed it, but not from what to what.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class AuditWithoutValuesAttribute : Attribute;
