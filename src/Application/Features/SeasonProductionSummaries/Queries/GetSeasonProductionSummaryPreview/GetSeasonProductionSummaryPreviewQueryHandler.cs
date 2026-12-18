using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetSeasonProductionSummaryPreview;

internal sealed class GetSeasonProductionSummaryPreviewQueryHandler(
    ISeasonProductionSummaryQueries summaryQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetSeasonProductionSummaryPreviewQuery, Result<SeasonProductionSummaryPreviewResponse>>
{
    public async Task<Result<SeasonProductionSummaryPreviewResponse>> Handle(
        GetSeasonProductionSummaryPreviewQuery request, CancellationToken cancellationToken)
    {
        var ownerId = await summaryQueries.GetOrchardOwnerIdByCropSeasonAsync(request.CropSeasonId, cancellationToken);
        if (ownerId is null || ownerId.Value != currentUser.Id)
        {
            return Result.Failure<SeasonProductionSummaryPreviewResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var isPublished = await summaryQueries.IsPublishedAsync(request.CropSeasonId, cancellationToken);
        if (isPublished)
        {
            return Result.Failure<SeasonProductionSummaryPreviewResponse>(SeasonProductionSummaryErrors.AlreadyPublished);
        }

        var preview = await summaryQueries.GetPreviewAsync(request.CropSeasonId, cancellationToken);
        if (preview is null || preview.HarvestRecordsCount == 0 || preview.TotalYield <= 0m)
        {
            return Result.Failure<SeasonProductionSummaryPreviewResponse>(SeasonProductionSummaryErrors.NoHarvestRecords);
        }

        return Result.Success(preview);
    }
}
