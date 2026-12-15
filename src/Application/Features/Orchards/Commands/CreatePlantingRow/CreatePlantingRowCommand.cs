using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.CreatePlantingRow;

public sealed record CreatePlantingRowCommand(
    Guid OrchardId,
    Guid ZoneId,
    string RowName,
    GeoJsonLineString RowLineGeometry) : ICommand<Result<PlantingRowResponse>>, ISpatialCommand;
