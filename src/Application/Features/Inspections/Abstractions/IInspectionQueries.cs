using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Inspections.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Inspections;

public interface IInspectionQueries
{
    Task<PaginatedList<InspectionSummaryResponse>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        InspectionScope? scope,
        InspectionOutcome? result,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken ct = default);

    Task<InspectionDetailResponse?> GetByIdAsync(
        Guid orchardId,
        Guid inspectionId,
        CancellationToken ct = default);
}
