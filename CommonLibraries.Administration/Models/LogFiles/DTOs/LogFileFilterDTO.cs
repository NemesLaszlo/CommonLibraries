using System.ComponentModel.DataAnnotations;
using CommonLibraries.Administration.Models.Audit;

namespace CommonLibraries.Administration.Models.LogFiles.DTOs;

/// <summary>Which log files. Without a value there is no limit.</summary>
internal class LogFileFilterDTO
{
    /// <summary>The files of this server.</summary>
    [MaxLength(AuditEntry.ServerLength)]
    public string? Server { get; set; }

    /// <summary>Files with lines from this moment on. With an offset; without one it is UTC.</summary>
    public DateTime? From { get; set; }

    /// <summary>Files with lines before this moment.</summary>
    public DateTime? To { get; set; }
}
