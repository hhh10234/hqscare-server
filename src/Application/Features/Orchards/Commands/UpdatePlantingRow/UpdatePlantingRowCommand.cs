using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.UpdatePlantingRow;

public sealed record UpdatePlantingRowCommand(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId,
    string RowName,
    GeoJsonLineString RowLineGeometry,
    string RowVersion) : ICommand<Result<UpdatePlantingRowResponse>>, ISpatialCommand;
