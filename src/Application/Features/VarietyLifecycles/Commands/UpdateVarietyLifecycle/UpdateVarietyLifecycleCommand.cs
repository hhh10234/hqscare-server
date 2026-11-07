using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;

public sealed record UpdateVarietyLifecycleCommand(
    Guid Id,
    DateOnly? EffectiveDate,
    string? RowVersion,
    string? Reason,
    List<CreateLifecycleStageInput>? Stages) : ICommand<Result<VarietyLifecycleDetailDto>>;
