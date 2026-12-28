using System.ComponentModel.DataAnnotations;
using CommonLibraries.Core.Pagination;

namespace CommonLibraries.Administration.Models.ApiErrors.DTOs;

/// <summary>Which page of the errors to read.</summary>
internal sealed class ApiErrorPageDTO : ApiErrorFilterDTO, IPaginationInput
{
    private int? _count;

    /// <summary>The most errors of the page. Never null, because that would mean all errors.</summary>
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
