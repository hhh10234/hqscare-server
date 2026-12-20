using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetPublishedSeasonProductionSummary;

internal sealed class GetPublishedSeasonProductionSummaryQueryHandler(
    ISeasonProductionSummaryQueries summaryQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetPublishedSeasonProductionSummaryQuery, Result<SeasonProductionSummaryResponse>>
{
    public async Task<Result<SeasonProductionSummaryResponse>> Handle(
        GetPublishedSeasonProductionSummaryQuery request, CancellationToken cancellationToken)
    {
        var isHtx = currentUser.IsInRole(Roles.CooperativeRepresentative);
        if (!isHtx)
        {
            var ownerId = await summaryQueries.GetOrchardOwnerIdByCropSeasonAsync(request.CropSeasonId, cancellationToken);
            if (ownerId is null || ownerId.Value != currentUser.Id)
            {
                return Result.Failure<SeasonProductionSummaryResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
            }
        }

        var summary = await summaryQueries.GetPublishedSummaryAsync(request.CropSeasonId, cancellationToken);
        if (summary is null)
        {
            return Result.Failure<SeasonProductionSummaryResponse>(SeasonProductionSummaryErrors.NotFound(request.CropSeasonId));
        }

        return Result.Success(summary);
    }
}
