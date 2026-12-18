using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonResults;

public sealed record GetCropSeasonResultsQuery(Guid CropSeasonId) : IQuery<Result<CropSeasonProductionResultsResponse>>;
