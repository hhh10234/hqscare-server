using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Findings.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Findings;

public interface IFindingQueries
{
    Task<PaginatedList<FindingSummaryDto>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        IReadOnlyList<FindingStatus>? statuses,
        bool? isUnresolved,
        InspectionScope? affectedScope,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken ct = default);

    Task<FindingDetailDto?> GetByIdAsync(
        Guid orchardId,
        Guid findingId,
        CancellationToken ct = default);
}
