using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;

public sealed record UpdateVarietyLifecycleCommand(
    Guid Id,
    DateOnly? EffectiveDate,
    string? RowVersion,
    string? Reason,
    List<CreateLifecycleStageInput>? Stages,
    string? ProtocolName = null,
    string? StandardCode = null,
    string? StandardVersion = null,
    string? TechnicalReference = null,
    ProtocolScopeType ScopeType = ProtocolScopeType.AllVarietyOrchards,
    List<Guid>? DesignatedOrchardIds = null,
    bool PublishImmediately = true,
    string? ApproverTechnicalTitle = null,
    string? ApproverCredentialRef = null,
    string? ChangeSummary = null,
    DateOnly? EffectiveTo = null,
    DateOnly? ReviewOn = null,
    List<Guid>? ExcludedOrchardIds = null,
    string? ImpactToken = null,
    bool? ExpectedOrchardScopesEnabled = null) : ICommand<Result<VarietyLifecycleDetailResponse>>, IProtocolProductMutationCommand;
