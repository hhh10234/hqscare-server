using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Varieties.Commands.UpdateVarietyStatus;

public sealed record UpdateVarietyStatusCommand(Guid Id, bool? IsActive, byte[] RowVersion) : ICommand;
