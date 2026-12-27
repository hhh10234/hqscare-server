using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;

public sealed record CreateVarietyLifecycleCommand(
    Guid? VarietyId,
    DateOnly? EffectiveDate,
    List<CreateLifecycleStageInput>? Stages,
    string? ProtocolCode = null,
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
    bool? ExpectedOrchardScopesEnabled = null) : ICommand<Result<CreateVarietyLifecycleResponse>>, IProtocolProductMutationCommand;
