using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

public sealed record UpdateVarietyLifecycleRequest(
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
    string? ChangeSummary = null);

public sealed record ReviewProtocolExceptionRequest(
    string? Decision,
    string? ReviewDecisionNote,
    string? ReviewerCredentialRef,
    string? RowVersion = null);
