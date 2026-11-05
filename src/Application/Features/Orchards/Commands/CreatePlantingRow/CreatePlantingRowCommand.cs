using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.CreatePlantingRow;

public sealed record CreatePlantingRowCommand(
    Guid OrchardId,
    Guid ZoneId,
    string RowCode,
    string RowName,
    GeoJsonLineStringDto RowLineGeometry) : ICommand<Result<PlantingRowDto>>, ISpatialCommand;
