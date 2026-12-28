using System.ComponentModel.DataAnnotations;
using CommonLibraries.Core.Pagination;

namespace CommonLibraries.Administration.Models.Audit.DTOs;

/// <summary>Which page of the audit to read.</summary>
internal sealed class AuditPageDTO : AuditFilterDTO, IPaginationInput
{
    private int? _count;

    /// <summary>The most entries of the page. Never null, because that would mean all entries.</summary>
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
