using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetSeasonProductionSummaryPreview;

public sealed record GetSeasonProductionSummaryPreviewQuery(Guid CropSeasonId)
    : IQuery<Result<SeasonProductionSummaryPreviewResponse>>;
