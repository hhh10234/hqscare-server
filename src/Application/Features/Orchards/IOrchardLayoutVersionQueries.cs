using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards;

public interface IOrchardLayoutVersionQueries
{
    Task<PaginatedList<OrchardLayoutVersionSummaryDto>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        Guid? cropSeasonId,
        string? sourceType,
        CancellationToken ct = default);

    Task<Result<OrchardLayoutVersionDetailDto>> GetDetailByIdAsync(
        Guid orchardId,
        Guid versionId,
        CancellationToken ct = default);
}
