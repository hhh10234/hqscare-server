using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.HarvestRecords.DTOs;

namespace HQSCare.Application.Features.HarvestRecords;

public interface IHarvestRecordQueries
{
    Task<PaginatedList<HarvestRecordDto>> GetListAsync(Guid cropSeasonId, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<HarvestRecordDto?> GetByIdAsync(Guid cropSeasonId, Guid harvestRecordId, CancellationToken ct = default);
}
