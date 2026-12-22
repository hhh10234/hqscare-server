using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetPublishedSeasonProductionSummary;

public sealed record GetPublishedSeasonProductionSummaryQuery(Guid CropSeasonId)
    : IQuery<Result<SeasonProductionSummaryResponse>>;
