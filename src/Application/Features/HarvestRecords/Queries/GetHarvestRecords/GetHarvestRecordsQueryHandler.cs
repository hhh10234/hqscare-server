using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecords;

internal sealed class GetHarvestRecordsQueryHandler(
    ISeasonProductionSummaryQueries seasonQueries,
    IHarvestRecordQueries recordQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetHarvestRecordsQuery, Result<PaginatedList<HarvestRecordResponse>>>
{
    public async Task<Result<PaginatedList<HarvestRecordResponse>>> Handle(
        GetHarvestRecordsQuery request,
        CancellationToken cancellationToken)
    {
        var ownerId = await seasonQueries.GetOrchardOwnerIdByCropSeasonAsync(request.CropSeasonId, cancellationToken);
        if (ownerId is null || ownerId.Value != currentUser.Id)
        {
            // harvest data is private to the orchard owner; 404 avoids leaking season existence
            return Result.Failure<PaginatedList<HarvestRecordResponse>>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var page = await recordQueries.GetListAsync(
            request.CropSeasonId,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        return Result.Success(page);
    }
}
