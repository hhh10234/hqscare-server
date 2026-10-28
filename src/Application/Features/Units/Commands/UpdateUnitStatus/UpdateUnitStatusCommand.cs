using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Units.Commands.UpdateUnitStatus;

public sealed record UpdateUnitStatusCommand(Guid Id, bool? IsActive, byte[] RowVersion) : ICommand;
