using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.CreatePlantingRowByName;

public sealed record CreatePlantingRowByNameCommand(
    Guid OrchardId,
    Guid ZoneId,
    string RowName,
    GeoJsonLineString RowLineGeometry) : ICommand<Result<PlantingRowNameOptionResponse>>, ISpatialCommand;
