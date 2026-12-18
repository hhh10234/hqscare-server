using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.HarvestRecords.Contracts;

namespace HQSCare.Application.Features.HarvestRecords;

public interface IHarvestRecordQueries
{
    Task<PaginatedList<HarvestRecordResponse>> GetListAsync(Guid cropSeasonId, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<HarvestRecordResponse?> GetByIdAsync(Guid cropSeasonId, Guid harvestRecordId, CancellationToken ct = default);
}
