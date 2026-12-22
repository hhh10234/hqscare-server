using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Units.Commands.CreateUnitByName;

public sealed record CreateUnitByNameCommand(string Name, string? Description,
    IReadOnlyList<InputProductLinkRequest>? InputProductLinks = null)
    : ICommand<Result<CreateUnitResponse>>;
