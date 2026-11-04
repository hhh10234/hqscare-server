using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.DeletePlantingRow;

public sealed record DeletePlantingRowCommand(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId,
    string RowVersion) : ICommand<Result>, ISpatialCommand;
