using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Administration.Models.Audit;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Administration;

/// <summary>
/// Implemented by the application's context, so the tables of the administration are in its database. It has to be the context that
/// stores the accounts too, because an entry of the audit is saved together with the change it is about. The application adds the
/// migration.
/// </summary>
public interface IAdministrationDbContext : IDbContext
{
    /// <summary>Who changed what.</summary>
    DbSet<AuditEntry> AuditEntries { get; }

    /// <summary>The errors that the API answered with.</summary>
    DbSet<ApiError> ApiErrors { get; }

    /// <summary>The settings that administrators changed.</summary>
    DbSet<StoredSetting> StoredSettings { get; }
}
