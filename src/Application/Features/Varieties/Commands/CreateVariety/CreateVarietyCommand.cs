using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Varieties.Commands.CreateVariety;

public sealed record CreateVarietyCommand(Guid FruitTypeId, string Code, string Name, string? Description)
    : ICommand<Result<CreateVarietyResponseDto>>;
