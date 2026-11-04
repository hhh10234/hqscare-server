using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.UpdatePlantingRow;

public sealed record UpdatePlantingRowCommand(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId,
    string RowName,
    GeoJsonLineStringDto RowLineGeometry,
    string RowVersion) : ICommand<Result<UpdatePlantingRowResponseDto>>, ISpatialCommand;
