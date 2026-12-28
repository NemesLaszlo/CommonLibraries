using System.ComponentModel.DataAnnotations;
using CommonLibraries.Core.Pagination;

namespace CommonLibraries.Administration.Models.LogFiles.DTOs;

/// <summary>Which page of the log files to read.</summary>
internal sealed class LogFilePageDTO : LogFileFilterDTO, IPaginationInput
{
    private int? _count;

    /// <summary>The most files of the page.</summary>
    [Range(1, 200)]
    public int? Count
    {
        get => _count ?? 50;
        set => _count = value;
    }

    /// <inheritdoc />
    [Range(0, int.MaxValue)]
    public int? Offset { get; set; }
}
