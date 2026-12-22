using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonDetail;

public sealed record GetCropSeasonDetailQuery(Guid Id) : IQuery<Result<CropSeasonDetailResponse>>;
