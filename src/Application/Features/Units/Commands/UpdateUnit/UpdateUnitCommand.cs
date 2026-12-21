using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Units.Contracts;

namespace HQSCare.Application.Features.Units.Commands.UpdateUnit;

public sealed record UpdateUnitCommand(
    Guid Id, string Name, string? Description, byte[] RowVersion,
    IReadOnlyList<InputProductLinkRequest>? InputProductLinks = null) : ICommand;
