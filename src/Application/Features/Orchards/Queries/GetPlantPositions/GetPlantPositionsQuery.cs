using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantPositions;

public sealed record GetPlantPositionsQuery(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId) : IQuery<Result<PlantPositionListResponse>>;
