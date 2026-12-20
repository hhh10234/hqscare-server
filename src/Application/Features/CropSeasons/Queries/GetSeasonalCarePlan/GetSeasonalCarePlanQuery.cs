using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetSeasonalCarePlan;

public sealed record GetSeasonalCarePlanQuery(Guid CropSeasonId)
    : IQuery<Result<SeasonalCarePlanDetailResponse>>;
