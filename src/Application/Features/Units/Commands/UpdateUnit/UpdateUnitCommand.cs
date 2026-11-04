using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Units.Commands.UpdateUnit;

public sealed record UpdateUnitCommand(
    Guid Id, string Name, string? Description, byte[] RowVersion) : ICommand;
