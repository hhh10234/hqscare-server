using HQSCare.Application.Features.VarietyLifecycles.DTOs;

namespace HQSCare.Api.Controllers;

public sealed record UpdateVarietyLifecycleRequest(
    DateOnly? EffectiveDate,
    string? RowVersion,
    string? Reason,
    List<CreateLifecycleStageInput>? Stages);
