using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.FruitTypes.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;

public sealed record CreateFruitTypeCommand(string Code, string Name, string? Description)
    : ICommand<Result<CreateFruitTypeResponseDto>>;
