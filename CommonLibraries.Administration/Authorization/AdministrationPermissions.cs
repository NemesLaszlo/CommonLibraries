using CommonLibraries.Accounts.Authorization;

namespace CommonLibraries.Administration.Authorization;

/// <summary>The permissions that the administration pages need. The application has them under these names among its own.</summary>
internal static class AdministrationPermissions
{
    /// <summary>The page Audit and its export.</summary>
    public const string AuditReader = "AuditReader";

    /// <summary>The page API errors and its export.</summary>
    public const string ErrorAuditReader = "ErrorAuditReader";

    /// <summary>The page Log files.</summary>
    public const string LogFilesReader = "LogFilesReader";

    /// <summary>The page Status.</summary>
    public const string StatusReader = "StatusReader";

    /// <summary>The page Settings, and all of the above.</summary>
    public const string SuperAdmin = AppPermissions.SuperAdmin;

    /// <summary>All of them.</summary>
    public static readonly string[] All = [AuditReader, ErrorAuditReader, LogFilesReader, StatusReader, SuperAdmin];
}
