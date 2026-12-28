using System.ComponentModel.DataAnnotations;
using CommonLibraries.Administration.Models.Audit;

namespace CommonLibraries.Administration.Settings;

/// <summary>What the section <c>Administration</c> says about this server itself. Changes need a restart.</summary>
internal class ServerSettings
{
    public const string Section = "Administration";

    /// <summary>
    /// The name of this server in the audit, the API errors, the log files and the status, at most 64 characters. Empty by default:
    /// the name of the computer.
    /// </summary>
    [MaxLength(AuditEntry.ServerLength)]
    public string ServerName { get; set; } = "";
}
