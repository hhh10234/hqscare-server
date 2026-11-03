using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Varieties.Commands.UpdateVariety;

public sealed record UpdateVarietyCommand(
    Guid Id, string Name, string? Description, byte[] RowVersion) : ICommand;
