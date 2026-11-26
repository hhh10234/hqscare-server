using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetSeasonalCarePlan;

internal sealed class GetSeasonalCarePlanQueryHandler(
    ISeasonalCarePlanQueries queries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetSeasonalCarePlanQuery, Result<SeasonalCarePlanDetailDto>>
{
    public async Task<Result<SeasonalCarePlanDetailDto>> Handle(
        GetSeasonalCarePlanQuery request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (request.CropSeasonId == Guid.Empty)
        {
            return Result.Failure<SeasonalCarePlanDetailDto>(ValidationError.FromItems([
                new ValidationErrorItem(
                    "cropSeasonId",
                    CropSeasonValidationCodes.IdRequired,
                    "Crop season identifier is required.")
            ]));
        }

        var todayVn = timeProvider.GetVietnamToday();
        var result = await queries.GetOverviewAsync(
            request.CropSeasonId,
            currentUser.Id,
            todayVn,
            ISeasonalCarePlanQueries.OverviewExpectedCaresHardLimit,
            cancellationToken);

        if (result.IsFailure)
        {
            return result;
        }

        var detail = result.Value;
        if (detail.ExpectedCares.Count > ISeasonalCarePlanQueries.OverviewExpectedCaresHardLimit)
        {
            return Result.Failure<SeasonalCarePlanDetailDto>(CropSeasonErrors.CarePlanReadLimitExceeded);
        }

        var normalizedItems = detail.ExpectedCares
            .Select(item => item with { IsOverdue = item.ExpectedDate < todayVn })
            .ToArray();

        return Result.Success(detail with { ExpectedCares = normalizedItems });
    }
}
