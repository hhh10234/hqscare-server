using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.SeasonProductionSummaries.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetPublishedSeasonProductionSummary;

internal sealed class GetPublishedSeasonProductionSummaryQueryHandler(
    ISeasonProductionSummaryQueries summaryQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetPublishedSeasonProductionSummaryQuery, Result<SeasonProductionSummaryDto>>
{
    public async Task<Result<SeasonProductionSummaryDto>> Handle(
        GetPublishedSeasonProductionSummaryQuery request, CancellationToken cancellationToken)
    {
        var isHtx = currentUser.IsInRole(Roles.CooperativeRepresentative);
        if (!isHtx)
        {
            var ownerId = await summaryQueries.GetOrchardOwnerIdByCropSeasonAsync(request.CropSeasonId, cancellationToken);
            if (ownerId is null || ownerId.Value != currentUser.Id)
            {
                return Result.Failure<SeasonProductionSummaryDto>(CropSeasonErrors.NotFound(request.CropSeasonId));
            }
        }

        var summary = await summaryQueries.GetPublishedSummaryAsync(request.CropSeasonId, cancellationToken);
        if (summary is null)
        {
            return Result.Failure<SeasonProductionSummaryDto>(SeasonProductionSummaryErrors.NotFound(request.CropSeasonId));
        }

        return Result.Success(summary);
    }
}
