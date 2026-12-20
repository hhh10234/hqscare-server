using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Queries.CompareCropSeasons;

internal sealed class CompareCropSeasonsQueryHandler(
    ICropSeasonQueries comparisonQueries,
    ICurrentUser currentUser)
    : IRequestHandler<CompareCropSeasonsQuery, Result<CropSeasonComparisonResponse>>
{
    public async Task<Result<CropSeasonComparisonResponse>> Handle(
        CompareCropSeasonsQuery request, CancellationToken cancellationToken)
    {
        var ownerId = await comparisonQueries.GetOrchardOwnerIdByZoneAsync(request.ZoneId, cancellationToken);
        if (ownerId is null || ownerId.Value != currentUser.Id)
        {
            return Result.Failure<CropSeasonComparisonResponse>(ZoneErrors.NotFound(request.ZoneId));
        }

        var matchingSeasonIds = await comparisonQueries.GetSeasonIdsBelongingToZoneAsync(
            request.ZoneId, request.SeasonIds, cancellationToken);

        if (matchingSeasonIds.Count != request.SeasonIds.Count)
        {
            var missingOrForeignId = request.SeasonIds.FirstOrDefault(id => !matchingSeasonIds.Contains(id));
            return Result.Failure<CropSeasonComparisonResponse>(CropSeasonErrors.NotFound(missingOrForeignId));
        }

        var result = await comparisonQueries.CompareSeasonsAsync(
            request.ZoneId, request.SeasonIds, cancellationToken);

        if (result is null)
        {
            return Result.Failure<CropSeasonComparisonResponse>(ZoneErrors.NotFound(request.ZoneId));
        }

        return Result.Success(result);
    }
}
