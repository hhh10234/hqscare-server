using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Varieties.Commands.CreateVarietyByName;

public sealed record CreateVarietyByNameCommand(Guid FruitTypeId, string Name, string? Description)
    : ICommand<Result<CreateVarietyResponse>>;
