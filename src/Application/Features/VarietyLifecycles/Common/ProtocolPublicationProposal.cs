using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Common;

internal sealed record ProtocolPublicationProposal(
    Guid? VarietyId, Guid? TargetId, string? RowVersion, DateOnly EffectiveDate, DateOnly? EffectiveTo,
    DateOnly? ReviewOn, string? ProtocolCode, string? ProtocolName, string? StandardCode,
    string? StandardVersion, string? TechnicalReference, ProtocolScopeType ScopeType,
    IReadOnlyList<Guid> Designated, IReadOnlyList<Guid> Excluded, string? Reason, string? ChangeSummary,
    IReadOnlyList<CreateLifecycleStageInput> Stages, bool Publish, string? ApproverTechnicalTitle,
    string? ApproverCredentialRef, string? ImpactToken)
{
    public static ProtocolPublicationProposal From(CreateVarietyLifecycleCommand request)
        => new(request.VarietyId, null, null, request.EffectiveDate!.Value, request.EffectiveTo, request.ReviewOn,
            request.ProtocolCode, request.ProtocolName, request.StandardCode, request.StandardVersion,
            request.TechnicalReference, request.ScopeType, request.DesignatedOrchardIds ?? [],
            request.ExcludedOrchardIds ?? [], request.ChangeSummary, request.ChangeSummary,
            request.Stages ?? [], request.PublishImmediately, request.ApproverTechnicalTitle,
            request.ApproverCredentialRef, request.ImpactToken);

    public static ProtocolPublicationProposal From(UpdateVarietyLifecycleCommand request)
        => new(null, request.Id, request.RowVersion, request.EffectiveDate!.Value, request.EffectiveTo, request.ReviewOn,
            null, request.ProtocolName, request.StandardCode, request.StandardVersion, request.TechnicalReference,
            request.ScopeType, request.DesignatedOrchardIds ?? [], request.ExcludedOrchardIds ?? [],
            request.Reason, request.ChangeSummary, request.Stages ?? [], request.PublishImmediately,
            request.ApproverTechnicalTitle, request.ApproverCredentialRef, request.ImpactToken);
}
