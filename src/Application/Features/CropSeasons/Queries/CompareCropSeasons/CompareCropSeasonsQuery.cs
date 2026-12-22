using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Queries.CompareCropSeasons;

public sealed record CompareCropSeasonsQuery(
    Guid ZoneId,
    IReadOnlyList<Guid> SeasonIds)
    : IQuery<Result<CropSeasonComparisonResponse>>;
