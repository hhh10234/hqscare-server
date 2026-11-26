using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestRecords.DTOs;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecord;

internal sealed class GetHarvestRecordQueryHandler(
    ISeasonProductionSummaryQueries seasonQueries,
    IHarvestRecordQueries recordQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetHarvestRecordQuery, Result<HarvestRecordDto>>
{
    public async Task<Result<HarvestRecordDto>> Handle(
        GetHarvestRecordQuery request,
        CancellationToken cancellationToken)
    {
        var ownerId = await seasonQueries.GetOrchardOwnerIdByCropSeasonAsync(request.CropSeasonId, cancellationToken);
        if (ownerId is null || ownerId.Value != currentUser.Id)
        {
            // harvest data is private to the orchard owner; 404 avoids leaking season existence
            return Result.Failure<HarvestRecordDto>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var record = await recordQueries.GetByIdAsync(
            request.CropSeasonId,
            request.HarvestRecordId,
            cancellationToken);

        if (record is null)
        {
            return Result.Failure<HarvestRecordDto>(HarvestRecordErrors.NotFound(request.HarvestRecordId));
        }

        return Result.Success(record);
    }
}
