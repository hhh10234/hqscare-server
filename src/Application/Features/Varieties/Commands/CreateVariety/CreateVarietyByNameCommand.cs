using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Varieties.Commands.CreateVariety;

public sealed record CreateVarietyByNameCommand(Guid FruitTypeId, string Name, string? Description)
    : ICommand<Result<CreateVarietyResponseDto>>;
