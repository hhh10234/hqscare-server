using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecord;

internal sealed class GetHarvestRecordQueryHandler(
    ISeasonProductionSummaryQueries seasonQueries,
    IHarvestRecordQueries recordQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetHarvestRecordQuery, Result<HarvestRecordResponse>>
{
    public async Task<Result<HarvestRecordResponse>> Handle(
        GetHarvestRecordQuery request,
        CancellationToken cancellationToken)
    {
        var ownerId = await seasonQueries.GetOrchardOwnerIdByCropSeasonAsync(request.CropSeasonId, cancellationToken);
        if (ownerId is null || ownerId.Value != currentUser.Id)
        {
            // harvest data is private to the orchard owner; 404 avoids leaking season existence
            return Result.Failure<HarvestRecordResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var record = await recordQueries.GetByIdAsync(
            request.CropSeasonId,
            request.HarvestRecordId,
            cancellationToken);

        if (record is null)
        {
            return Result.Failure<HarvestRecordResponse>(HarvestRecordErrors.NotFound(request.HarvestRecordId));
        }

        return Result.Success(record);
    }
}
