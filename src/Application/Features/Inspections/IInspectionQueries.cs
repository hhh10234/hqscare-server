using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Inspections.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Inspections;

public interface IInspectionQueries
{
    Task<PaginatedList<InspectionSummaryDto>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        InspectionScope? scope,
        InspectionOutcome? result,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken ct = default);

    Task<InspectionDetailDto?> GetByIdAsync(
        Guid orchardId,
        Guid inspectionId,
        CancellationToken ct = default);
}
