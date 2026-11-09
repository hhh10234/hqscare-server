using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;

public sealed record CreateVarietyLifecycleCommand(
    Guid? VarietyId,
    DateOnly? EffectiveDate,
    List<CreateLifecycleStageInput>? Stages) : ICommand<Result<CreateVarietyLifecycleResponseDto>>;
