using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Plants.Queries.GetPlantPositionHistory;

public sealed record GetPlantPositionHistoryQuery(Guid PositionId) : IQuery<Result<PlantPositionHistoryResponse>>;
