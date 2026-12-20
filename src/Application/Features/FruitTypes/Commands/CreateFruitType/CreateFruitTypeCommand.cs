using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;

public sealed record CreateFruitTypeCommand(string Name, string? Description)
    : ICommand<Result<CreateFruitTypeResponse>>;
