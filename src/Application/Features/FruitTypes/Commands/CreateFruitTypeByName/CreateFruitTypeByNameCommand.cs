using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.FruitTypes.Commands.CreateFruitTypeByName;

public sealed record CreateFruitTypeByNameCommand(string Name, string? Description)
    : ICommand<Result<CreateFruitTypeResponse>>;
