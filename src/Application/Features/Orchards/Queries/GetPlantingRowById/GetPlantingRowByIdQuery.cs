using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantingRowById;

public sealed record GetPlantingRowByIdQuery(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId) : IQuery<Result<PlantingRowResponse>>;
