using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Units.Commands.CreateUnit;

public sealed record CreateUnitCommand(string Code, string Name, string? Description,
    IReadOnlyList<InputProductLinkRequest>? InputProductLinks = null)
    : ICommand<Result<CreateUnitResponse>>;
