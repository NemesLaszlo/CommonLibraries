namespace CommonLibraries.Administration.Models.Audit;

/// <summary>
/// The kinds of audit entries that the library writes. Their names are stored, so none is ever renamed. An application adds its own
/// with <see cref="AdministrationBuilder.AddAuditKinds{TKind}"/>.
/// </summary>
public enum AdministrationAuditKind
{
    /// <summary>A server of the application has started.</summary>
    ApplicationStarted,

    /// <summary>A server of the application was stopped. After a crash there is no such entry.</summary>
    ApplicationStopped,

    /// <summary>The account was created as the first administrator.</summary>
    AccountFirstAdministrator,

    /// <summary>The account was created.</summary>
    AccountCreated,

    /// <summary>The account may not sign in any more.</summary>
    AccountDisabled,

    /// <summary>The account may sign in again.</summary>
    AccountEnabled,

    /// <summary>The account was deleted.</summary>
    AccountDeleted,

    /// <summary>The account got or lost permissions.</summary>
    AccountPermissionsChanged,

    /// <summary>An administrator made a link to a new password.</summary>
    AccountPasswordResetByAdministrator,

    /// <summary>Somebody entered wrong passwords for the account until they had to wait.</summary>
    AccountSignInBlocked,

    /// <summary>The command line made the account an administrator.</summary>
    AccountMadeAdministrator,

    /// <summary>The user linked a login at Microsoft, Google or Okta to the account.</summary>
    AccountLoginLinked,

    /// <summary>A linked login was removed, by the user or by a new password.</summary>
    AccountLoginUnlinked,

    /// <summary>Something else happened to the account, which has no kind of its own here. The field <c>Event</c> names it.</summary>
    AccountChanged,

    /// <summary>Settings were saved.</summary>
    AppConfigChanged,

    /// <summary>Settings went back to their defaults.</summary>
    AppConfigReset,

    /// <summary>The application got a new logo.</summary>
    LogoChanged,

    /// <summary>The logo was removed.</summary>
    LogoRemoved,

    /// <summary>Somebody read a log file.</summary>
    LogFileViewed,

    /// <summary>Somebody searched the log files.</summary>
    LogFilesSearched,

    /// <summary>Somebody downloaded log files.</summary>
    LogFilesDownloaded,

    /// <summary>Somebody exported the audit.</summary>
    AuditExported,

    /// <summary>Somebody exported the API errors.</summary>
    ApiErrorsExported
}
