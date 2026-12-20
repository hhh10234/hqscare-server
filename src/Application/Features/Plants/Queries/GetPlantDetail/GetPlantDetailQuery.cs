using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Plants.Queries.GetPlantDetail;

public sealed record GetPlantDetailQuery(Guid Id) : IQuery<Result<PlantDetailResponse>>;
