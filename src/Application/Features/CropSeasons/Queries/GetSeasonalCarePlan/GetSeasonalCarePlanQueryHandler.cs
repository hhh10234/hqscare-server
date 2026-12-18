using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetSeasonalCarePlan;

internal sealed class GetSeasonalCarePlanQueryHandler(
    ICropSeasonQueries queries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetSeasonalCarePlanQuery, Result<SeasonalCarePlanDetailResponse>>
{
    public async Task<Result<SeasonalCarePlanDetailResponse>> Handle(
        GetSeasonalCarePlanQuery request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (request.CropSeasonId == Guid.Empty)
        {
            return Result.Failure<SeasonalCarePlanDetailResponse>(ValidationError.FromItems([
                new ValidationErrorItem(
                    "cropSeasonId",
                    CropSeasonValidationCodes.IdRequired,
                    "Crop season identifier is required.")
            ]));
        }

        var todayVn = timeProvider.GetVietnamToday();
        var result = await queries.GetCarePlanOverviewAsync(
            request.CropSeasonId,
            currentUser.Id,
            todayVn,
            ICropSeasonQueries.OverviewExpectedCaresHardLimit,
            cancellationToken);

        if (result.IsFailure)
        {
            return result;
        }

        var detail = result.Value;
        if (detail.ExpectedCares.Count > ICropSeasonQueries.OverviewExpectedCaresHardLimit)
        {
            return Result.Failure<SeasonalCarePlanDetailResponse>(CropSeasonErrors.CarePlanReadLimitExceeded);
        }

        var normalizedItems = detail.ExpectedCares
            .Select(item => item with { IsOverdue = item.ExpectedDate < todayVn })
            .ToArray();

        return Result.Success(detail with { ExpectedCares = normalizedItems });
    }
}
