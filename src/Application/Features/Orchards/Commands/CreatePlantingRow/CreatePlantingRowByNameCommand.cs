using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.CreatePlantingRow;

public sealed record CreatePlantingRowByNameCommand(
    Guid OrchardId,
    Guid ZoneId,
    string RowName,
    GeoJsonLineStringDto RowLineGeometry) : ICommand<Result<PlantingRowNameOptionDto>>, ISpatialCommand;
