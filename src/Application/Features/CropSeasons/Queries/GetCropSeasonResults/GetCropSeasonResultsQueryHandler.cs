using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonResults;

internal sealed class GetCropSeasonResultsQueryHandler(
    ISeasonProductionSummaryQueries seasonQueries,
    ICropSeasonQueries resultQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetCropSeasonResultsQuery, Result<CropSeasonProductionResultsResponse>>
{
    public async Task<Result<CropSeasonProductionResultsResponse>> Handle(
        GetCropSeasonResultsQuery request,
        CancellationToken cancellationToken)
    {
        var ownerId = await seasonQueries.GetOrchardOwnerIdByCropSeasonAsync(request.CropSeasonId, cancellationToken);
        if (ownerId is null || ownerId.Value != currentUser.Id)
        {
            // season results are private orchard finances; 404 avoids leaking season existence
            return Result.Failure<CropSeasonProductionResultsResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var asOfDate = timeProvider.GetVietnamToday();
        var results = await resultQueries.GetResultsAsync(request.CropSeasonId, asOfDate, cancellationToken);
        if (results is null)
        {
            return Result.Failure<CropSeasonProductionResultsResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        return Result.Success(results);
    }
}
